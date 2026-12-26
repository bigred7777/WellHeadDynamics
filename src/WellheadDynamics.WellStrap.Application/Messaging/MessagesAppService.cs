using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Permissions;

namespace WellheadDynamics.WellStrap.Messaging;

[Authorize(WellStrapPermissions.Messages)]
public class MessagesAppService : WellStrapAppService, IMessagesAppService
{
    /// <summary>The most people New is given at once; typing narrows them.</summary>
    private const int MaxPeople = 50;

    /// <summary>The most that "what is new" hands over at once. A page that has been away longer reads the latest again.</summary>
    private const int MaxNew = 200;

    /// <summary>How far before the last message seen "what is new" looks again, for two sent in the same moment.</summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromSeconds(10);

    private readonly IRepository<Conversation, Guid> _conversations;
    private readonly IRepository<Message, Guid> _messages;
    private readonly ConversationManager _manager;
    private readonly People _people;
    private readonly SupportManager _support;
    private readonly SupportPages _supportPages;
    private readonly IRepository<SupportConversation, Guid> _supportConversations;
    private readonly IRepository<SupportMessage, Guid> _supportMessages;
    private readonly WellheadDynamics.WellStrap.ScheduledMail.TenantAddress _address;

    public MessagesAppService(
        IRepository<Conversation, Guid> conversations, IRepository<Message, Guid> messages, ConversationManager manager, People people,
        SupportManager support, SupportPages supportPages, IRepository<SupportConversation, Guid> supportConversations,
        IRepository<SupportMessage, Guid> supportMessages, WellheadDynamics.WellStrap.ScheduledMail.TenantAddress address)
    {
        _support = support;
        _supportPages = supportPages;
        _supportConversations = supportConversations;
        _supportMessages = supportMessages;
        _address = address;
        _conversations = conversations;
        _messages = messages;
        _manager = manager;
        _people = people;
    }

    private Guid Me()
    {
        if (CurrentTenant.Id == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.TenantOnly);
        }

        return CurrentUser.Id ?? throw new BusinessException(WellStrapDomainErrorCodes.Messages.TenantOnly);
    }

    private async Task<MessageTimes> TimesAsync()
    {
        var now = await TenantClock.NowAsync();
        return new MessageTimes(now.Zone, now.Utc);
    }

    public virtual async Task<MessagesListDto> GetListAsync()
    {
        var me = Me();
        var times = await TimesAsync();
        var mine = (await _conversations.GetListAsync(x => (x.LowUserId == me || x.HighUserId == me) && x.LastMessageUtc != null))
            .OrderByDescending(x => x.LastMessageUtc).ThenBy(x => x.Id).ToList();
        var support = await SupportSummaryAsync(me, times);
        if (mine.Count == 0)
        {
            return new MessagesListDto { Support = support };
        }

        var conversations = await _conversations.GetQueryableAsync();
        var messages = await _messages.GetQueryableAsync();
        var last = (await AsyncExecuter.ToListAsync(
                from m in messages
                join c in conversations on m.ConversationId equals c.Id
                where (c.LowUserId == me || c.HighUserId == me) && m.SentUtc == c.LastMessageUtc
                select new { m.ConversationId, m.SenderId, m.Text }))
            .GroupBy(x => x.ConversationId).ToDictionary(x => x.Key, x => x.First());
        var unread = (await AsyncExecuter.ToListAsync(
                from row in Unread(messages, conversations, me)
                group row by row.ConversationId into g
                select new { ConversationId = g.Key, Count = g.Count() }))
            .ToDictionary(x => x.ConversationId, x => x.Count);
        var people = await _people.NamedAsync(mine.Select(x => x.Other(me)));

        return new MessagesListDto
        {
            Support = support,
            Conversations = mine.Select(x => new ConversationSummaryDto
            {
                Id = x.Id,
                Person = people.GetValueOrDefault(x.Other(me)) ?? People.Unknown(x.Other(me)),
                LastText = last.TryGetValue(x.Id, out var message) ? MessageTimes.Preview(message.Text) : "",
                LastIsMine = last.TryGetValue(x.Id, out message) && message.SenderId == me,
                LastAtText = times.Short(x.LastMessageUtc!.Value),
                Unread = unread.GetValueOrDefault(x.Id)
            }).ToList()
        };
    }

    public virtual async Task<List<PersonDto>> GetPeopleAsync(string? filter) => await _people.WritableAsync(Me(), filter, MaxPeople);

    public virtual async Task<ConversationDto> GetAsync(Guid id, Guid? before)
    {
        var me = Me();
        var conversation = await _manager.MineAsync(id, me);
        return await PageAsync(conversation, me, before, read: before == null);
    }

    public virtual async Task<List<MessageDto>> GetNewAsync(Guid id, Guid? after)
    {
        var me = Me();
        var conversation = await _manager.MineAsync(id, me);
        if (after == null)
        {
            return (await PageAsync(conversation, me, null, read: false)).Messages;
        }

        var from = (await CursorAsync(conversation, after.Value)).SentUtc - LookBack;
        var query = (await _messages.GetQueryableAsync())
            .Where(x => x.ConversationId == conversation.Id && x.SentUtc > from && x.Id != after.Value)
            .OrderByDescending(x => x.SentUtc).Take(MaxNew);
        var times = await TimesAsync();
        return (await AsyncExecuter.ToListAsync(query)).OrderBy(x => x.SentUtc).Select(x => Describe(x, me, times)).ToList();
    }

    public virtual async Task<int> GetUnreadCountAsync()
    {
        var me = Me();
        var tenant = CurrentTenant.Id!.Value;
        var between = await AsyncExecuter.CountAsync(Unread(await _messages.GetQueryableAsync(), await _conversations.GetQueryableAsync(), me));
        // Support's answers are kept with the host, so they are a second question, to that database.
        return between + await AsyncExecuter.CountAsync(UnreadFromSupport(await _supportMessages.GetQueryableAsync(), await _supportConversations.GetQueryableAsync(), tenant, me));
    }

    public virtual async Task<SupportConversationDto> GetSupportAsync(Guid? before)
    {
        var me = Me();
        var conversation = await _support.OfPersonAsync(CurrentTenant.Id!.Value, me);
        if (conversation == null)
        {
            return before == null ? new SupportConversationDto() : throw new EntityNotFoundException(typeof(SupportMessage), before.Value);
        }

        return await SupportPageAsync(conversation, before, read: before == null);
    }

    public virtual async Task<List<SupportMessageDto>> GetSupportNewAsync(Guid? after)
    {
        var me = Me();
        var conversation = await _support.OfPersonAsync(CurrentTenant.Id!.Value, me);
        if (conversation == null)
        {
            return after == null ? new List<SupportMessageDto>() : throw new EntityNotFoundException(typeof(SupportMessage), after.Value);
        }

        var times = await TimesAsync();
        return (await _supportPages.NewAsync(conversation.Id, after)).Select(x => DescribeSupport(x, times)).ToList();
    }

    public virtual async Task<SupportConversationDto> SendToSupportAsync(SendTextDto input)
    {
        var me = Me();
        var tenant = CurrentTenant.Id!.Value;
        var asker = await _people.AskerAsync(tenant, me, await _address.TenantNameAsync());
        var message = await _support.AskAsync(asker, input.Text);
        return await SupportPageAsync(await _support.GetAsync(message.ConversationId), null, read: true);
    }

    public virtual async Task MarkSupportReadAsync()
    {
        var me = Me();
        var conversation = await _support.OfPersonAsync(CurrentTenant.Id!.Value, me);
        if (conversation?.LastMessageUtc != null)
        {
            await _support.MarkReadByPersonAsync(conversation.Id, conversation.LastMessageUtc.Value);
        }
    }

    /// <summary>Support's answers the person has not read.</summary>
    private static IQueryable<SupportMessage> UnreadFromSupport(IQueryable<SupportMessage> messages, IQueryable<SupportConversation> conversations, Guid tenant, Guid me) =>
        from m in messages
        join c in conversations on m.ConversationId equals c.Id
        where c.CustomerTenantId == tenant && c.CustomerUserId == me && m.FromSupport
              && (c.PersonReadThroughUtc == null || m.SentUtc > c.PersonReadThroughUtc)
        select m;

    private async Task<SupportSummaryDto> SupportSummaryAsync(Guid me, MessageTimes times)
    {
        var tenant = CurrentTenant.Id!.Value;
        var conversation = await _support.OfPersonAsync(tenant, me);
        if (conversation?.LastMessageUtc == null)
        {
            return new SupportSummaryDto();
        }

        var messages = await _supportMessages.GetQueryableAsync();
        var last = await AsyncExecuter.FirstOrDefaultAsync(messages.Where(x => x.ConversationId == conversation.Id).OrderByDescending(x => x.SentUtc));
        return new SupportSummaryDto
        {
            LastText = last == null ? "" : MessageTimes.Preview(last.Text),
            LastIsMine = last is { FromSupport: false },
            LastFrom = last is { FromSupport: true } ? FromSupport(last) : null,
            LastAtText = times.Short(conversation.LastMessageUtc.Value),
            Unread = await AsyncExecuter.CountAsync(UnreadFromSupport(messages, await _supportConversations.GetQueryableAsync(), tenant, me))
        };
    }

    private async Task<SupportConversationDto> SupportPageAsync(SupportConversation conversation, Guid? before, bool read)
    {
        var (shown, hasEarlier) = await _supportPages.PageAsync(conversation.Id, before);
        if (read && shown.Count > 0)
        {
            await _support.MarkReadByPersonAsync(conversation.Id, shown[^1].SentUtc);
        }

        var times = await TimesAsync();
        return new SupportConversationDto { Messages = shown.Select(x => DescribeSupport(x, times)).ToList(), HasEarlier = hasEarlier };
    }

    /// <summary>How an answer is headed for the person: support, and a first name. Nothing else of who wrote it leaves here.</summary>
    private static string FromSupport(SupportMessage message) => $"Support · {message.SenderFirstName}";

    private static SupportMessageDto DescribeSupport(SupportMessage message, MessageTimes times) => new()
    {
        Id = message.Id,
        Mine = !message.FromSupport,
        From = message.FromSupport ? FromSupport(message) : null,
        Text = message.Text,
        AtText = times.Time(message.SentUtc),
        DayText = times.Day(message.SentUtc)
    };

    public virtual async Task<ConversationDto> SendAsync(SendMessageDto input)
    {
        var me = Me();
        if (input.ToUserId != me && (await _people.FindAsync(input.ToUserId))?.CanBeWritten != true)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.Gone);
        }

        var message = await _manager.SendAsync(me, input.ToUserId, input.Text);
        return await PageAsync(await _manager.MineAsync(message.ConversationId, me), me, null, read: true);
    }

    public virtual async Task MarkReadAsync(Guid id)
    {
        var me = Me();
        var conversation = await _manager.MineAsync(id, me);
        var latest = await AsyncExecuter.FirstOrDefaultAsync(
            (await _messages.GetQueryableAsync()).Where(x => x.ConversationId == id).OrderByDescending(x => x.SentUtc).Select(x => (DateTime?)x.SentUtc));
        await ReadAsync(conversation, me, latest);
    }

    /// <summary>The other person's messages the caller has not read, over all the caller's conversations.</summary>
    private static IQueryable<Message> Unread(IQueryable<Message> messages, IQueryable<Conversation> conversations, Guid me) =>
        from m in messages
        join c in conversations on m.ConversationId equals c.Id
        where m.SenderId != me
              && ((c.LowUserId == me && (c.LowReadThroughUtc == null || m.SentUtc > c.LowReadThroughUtc))
                  || (c.HighUserId == me && (c.HighReadThroughUtc == null || m.SentUtc > c.HighReadThroughUtc)))
        select m;

    private async Task<Message> CursorAsync(Conversation conversation, Guid messageId)
    {
        var message = await _messages.FindAsync(messageId);
        return message != null && message.ConversationId == conversation.Id ? message : throw new EntityNotFoundException(typeof(Message), messageId);
    }

    private async Task<ConversationDto> PageAsync(Conversation conversation, Guid me, Guid? before, bool read)
    {
        var query = (await _messages.GetQueryableAsync()).Where(x => x.ConversationId == conversation.Id);
        if (before != null)
        {
            var cursor = (await CursorAsync(conversation, before.Value)).SentUtc;
            query = query.Where(x => x.SentUtc < cursor);
        }

        var page = await AsyncExecuter.ToListAsync(query.OrderByDescending(x => x.SentUtc).Take(MessagingConsts.PageSize + 1));
        var shown = page.Take(MessagingConsts.PageSize).OrderBy(x => x.SentUtc).ToList();
        if (read && shown.Count > 0)
        {
            await ReadAsync(conversation, me, shown[^1].SentUtc);
        }

        var other = conversation.Other(me);
        var times = await TimesAsync();
        return new ConversationDto
        {
            Id = conversation.Id,
            Person = await _people.FindAsync(other) ?? People.Unknown(other),
            Messages = shown.Select(x => Describe(x, me, times)).ToList(),
            HasEarlier = page.Count > MessagingConsts.PageSize
        };
    }

    private async Task ReadAsync(Conversation conversation, Guid me, DateTime? through)
    {
        if (through == null || conversation.ReadThrough(me) >= through)
        {
            return;
        }

        conversation.MarkRead(me, through.Value);
        await _conversations.UpdateAsync(conversation, autoSave: true);
    }

    private static MessageDto Describe(Message message, Guid me, MessageTimes times) => new()
    {
        Id = message.Id,
        Mine = message.SenderId == me,
        Text = message.Text,
        AtText = times.Time(message.SentUtc),
        DayText = times.Day(message.SentUtc)
    };
}
