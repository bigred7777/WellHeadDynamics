using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Permissions;

namespace WellheadDynamics.WellStrap.Messaging;

[Authorize(WellStrapPermissions.Support)]
public class SupportInboxAppService : WellStrapAppService, ISupportInboxAppService
{
    /// <summary>The most answered conversations the inbox lists beneath those that wait.</summary>
    private const int MaxAnswered = 200;

    private readonly IRepository<SupportConversation, Guid> _conversations;
    private readonly IRepository<SupportMessage, Guid> _messages;
    private readonly IRepository<SupportRead, Guid> _reads;
    private readonly SupportManager _manager;
    private readonly SupportPages _pages;
    private readonly IIdentityUserRepository _users;

    public SupportInboxAppService(
        IRepository<SupportConversation, Guid> conversations, IRepository<SupportMessage, Guid> messages, IRepository<SupportRead, Guid> reads,
        SupportManager manager, SupportPages pages, IIdentityUserRepository users)
    {
        _conversations = conversations;
        _messages = messages;
        _reads = reads;
        _manager = manager;
        _pages = pages;
        _users = users;
    }

    /// <summary>The caller, who must be on the host side: inside a tenant there is no inbox.</summary>
    private Guid Me()
    {
        if (CurrentTenant.Id != null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.HostOnly);
        }

        return CurrentUser.Id ?? throw new AbpAuthorizationException();
    }

    private async Task<MessageTimes> TimesAsync()
    {
        var now = await TenantClock.NowAsync();
        return new MessageTimes(now.Zone, now.Utc);
    }

    public virtual async Task<SupportInboxDto> GetListAsync()
    {
        var me = Me();
        var times = await TimesAsync();
        var conversations = await _conversations.GetQueryableAsync();
        var messages = await _messages.GetQueryableAsync();
        var reads = (await _reads.GetQueryableAsync()).Where(x => x.HostUserId == me);

        var waiting = await AsyncExecuter.ToListAsync(conversations.Where(x => x.WaitingSinceUtc != null).OrderBy(x => x.WaitingSinceUtc));
        var answered = await AsyncExecuter.ToListAsync(
            conversations.Where(x => x.WaitingSinceUtc == null && x.LastMessageUtc != null).OrderByDescending(x => x.LastMessageUtc).Take(MaxAnswered));
        var shown = waiting.Concat(answered).ToList();
        var ids = shown.Select(x => x.Id).ToList();

        var last = (await AsyncExecuter.ToListAsync(
                from m in messages
                join c in conversations on m.ConversationId equals c.Id
                where ids.Contains(c.Id) && m.SentUtc == c.LastMessageUtc
                select new { m.ConversationId, m.FromSupport, m.SenderFirstName, m.Text }))
            .GroupBy(x => x.ConversationId).ToDictionary(x => x.Key, x => x.First());
        var unread = (await AsyncExecuter.ToListAsync(
                from m in messages
                where !m.FromSupport && ids.Contains(m.ConversationId)
                join r in reads on m.ConversationId equals r.ConversationId into mine
                from r in mine.DefaultIfEmpty()
                where r == null || m.SentUtc > r.ReadThroughUtc
                group m by m.ConversationId into g
                select new { ConversationId = g.Key, Count = g.Count() }))
            .ToDictionary(x => x.ConversationId, x => x.Count);

        return new SupportInboxDto
        {
            Waiting = waiting.Count,
            Conversations = shown.Select(x =>
            {
                last.TryGetValue(x.Id, out var message);
                return new SupportInboxRowDto
                {
                    Id = x.Id,
                    PersonName = x.PersonName,
                    OrganizationName = x.OrganizationName,
                    LastText = message == null ? "" : MessageTimes.Preview(message.Text),
                    LastFrom = message is { FromSupport: true } ? message.SenderFirstName : null,
                    LastAtText = x.LastMessageUtc == null ? "" : times.Short(x.LastMessageUtc.Value),
                    IsWaiting = x.WaitingSinceUtc != null,
                    Unread = unread.GetValueOrDefault(x.Id)
                };
            }).ToList()
        };
    }

    public virtual async Task<SupportThreadDto> GetAsync(Guid id, Guid? before)
    {
        var me = Me();
        return await ThreadAsync(await _manager.GetAsync(id), me, before, read: before == null);
    }

    public virtual async Task<List<SupportMessageDto>> GetNewAsync(Guid id, Guid? after)
    {
        Me();
        var conversation = await _manager.GetAsync(id);
        var times = await TimesAsync();
        return (await _pages.NewAsync(conversation.Id, after)).Select(x => Describe(x, times)).ToList();
    }

    public virtual async Task<int> GetWaitingCountAsync()
    {
        Me();
        return await _conversations.CountAsync(x => x.WaitingSinceUtc != null);
    }

    public virtual async Task<SupportThreadDto> AnswerAsync(Guid id, SendTextDto input)
    {
        var me = Me();
        var user = await _users.FindAsync(me);
        var first = SupportManager.FirstName(user?.Name, user?.UserName ?? CurrentUser.UserName ?? "");
        await _manager.AnswerAsync(id, me, first, input.Text);
        return await ThreadAsync(await _manager.GetAsync(id), me, null, read: true);
    }

    public virtual async Task MarkReadAsync(Guid id)
    {
        var me = Me();
        var conversation = await _manager.GetAsync(id);
        if (conversation.LastMessageUtc != null)
        {
            await _manager.MarkReadBySupportAsync(conversation.Id, me, conversation.LastMessageUtc.Value);
        }
    }

    private async Task<SupportThreadDto> ThreadAsync(SupportConversation conversation, Guid me, Guid? before, bool read)
    {
        var (shown, hasEarlier) = await _pages.PageAsync(conversation.Id, before);
        if (read && shown.Count > 0)
        {
            await _manager.MarkReadBySupportAsync(conversation.Id, me, shown[^1].SentUtc);
        }

        var times = await TimesAsync();
        return new SupportThreadDto
        {
            Id = conversation.Id,
            PersonName = conversation.PersonName,
            OrganizationName = conversation.OrganizationName,
            RolesText = conversation.RolesText,
            Address = conversation.Address,
            IsWaiting = conversation.WaitingSinceUtc != null,
            Messages = shown.Select(x => Describe(x, times)).ToList(),
            HasEarlier = hasEarlier
        };
    }

    /// <summary>On this side an answer is support's own, under the first name of whoever wrote it.</summary>
    private static SupportMessageDto Describe(SupportMessage message, MessageTimes times) => new()
    {
        Id = message.Id,
        Mine = message.FromSupport,
        From = message.FromSupport ? message.SenderFirstName : null,
        Text = message.Text,
        AtText = times.Time(message.SentUtc),
        DayText = times.Day(message.SentUtc)
    };
}
