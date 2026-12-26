using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>
/// The rules of writing to support and answering. Everything here is done with the host as the
/// current tenant, whoever is asking, because that is where these conversations are kept. Support
/// never begins one: there is only asking, and answering what was asked.
/// </summary>
public class SupportManager : DomainService
{
    /// <summary>The moment, from the one clock the product reads.</summary>
    private WellheadDynamics.WellStrap.Timing.TenantClock TenantClock => LazyServiceProvider.LazyGetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>();

    private readonly IRepository<SupportConversation, Guid> _conversations;
    private readonly IRepository<SupportMessage, Guid> _messages;
    private readonly IRepository<SupportRead, Guid> _reads;
    private readonly SendingLimit _limit;
    private readonly IUnitOfWorkManager _work;

    public SupportManager(
        IRepository<SupportConversation, Guid> conversations, IRepository<SupportMessage, Guid> messages, IRepository<SupportRead, Guid> reads,
        SendingLimit limit, IUnitOfWorkManager work)
    {
        _conversations = conversations;
        _messages = messages;
        _reads = reads;
        _limit = limit;
        _work = work;
    }

    /// <summary>A person writes to support. Called as the person, in their tenant.</summary>
    public virtual async Task<SupportMessage> AskAsync(Asker asker, string text)
    {
        var clean = MessageText.Checked(text);
        await _limit.CheckAsync(asker.UserId);
        using (CurrentTenant.Change(null))
        {
            var conversation = await FindAsync(asker.TenantId, asker.UserId) ?? await MakeAsync(asker);
            var message = new SupportMessage(GuidGenerator.Create(), conversation.Id, false, asker.UserId, null, clean, MessageText.After(conversation.LastMessageUtc, (await TenantClock.NowAsync()).Utc));
            await _messages.InsertAsync(message, autoSave: true);
            conversation.Seen(asker);
            conversation.Asked(message.SentUtc);
            await _conversations.UpdateAsync(conversation, autoSave: true);
            return message;
        }
    }

    /// <summary>Support answers a conversation someone has begun. It stops waiting, for everyone who answers.</summary>
    public virtual async Task<SupportMessage> AnswerAsync(Guid conversationId, Guid hostUserId, string firstName, string text)
    {
        var clean = MessageText.Checked(text);
        using (CurrentTenant.Change(null))
        {
            await _limit.CheckAsync(hostUserId);
            var conversation = await GetAsync(conversationId);
            var message = new SupportMessage(GuidGenerator.Create(), conversation.Id, true, hostUserId, firstName, clean, MessageText.After(conversation.LastMessageUtc, (await TenantClock.NowAsync()).Utc));
            await _messages.InsertAsync(message, autoSave: true);
            conversation.Answered(message.SentUtc);
            await _conversations.UpdateAsync(conversation, autoSave: true);
            await MarkReadBySupportAsync(conversation.Id, hostUserId, message.SentUtc);
            return message;
        }
    }

    public virtual async Task<SupportConversation?> OfPersonAsync(Guid tenantId, Guid userId)
    {
        using (CurrentTenant.Change(null))
        {
            return await FindAsync(tenantId, userId);
        }
    }

    public virtual async Task<SupportConversation> GetAsync(Guid conversationId)
    {
        using (CurrentTenant.Change(null))
        {
            return await _conversations.FindAsync(conversationId) ?? throw new EntityNotFoundException(typeof(SupportConversation), conversationId);
        }
    }

    public virtual async Task MarkReadByPersonAsync(Guid conversationId, DateTime through)
    {
        using (CurrentTenant.Change(null))
        {
            var conversation = await GetAsync(conversationId);
            if (conversation.PersonReadThroughUtc >= through)
            {
                return;
            }

            conversation.ReadByPerson(through);
            await _conversations.UpdateAsync(conversation, autoSave: true);
        }
    }

    public virtual async Task MarkReadBySupportAsync(Guid conversationId, Guid hostUserId, DateTime through)
    {
        using (CurrentTenant.Change(null))
        {
            var read = await _reads.FirstOrDefaultAsync(x => x.ConversationId == conversationId && x.HostUserId == hostUserId);
            if (read == null)
            {
                await _reads.InsertAsync(new SupportRead(GuidGenerator.Create(), conversationId, hostUserId, through), autoSave: true);
            }
            else if (read.Through(through))
            {
                await _reads.UpdateAsync(read, autoSave: true);
            }
        }
    }

    /// <summary>
    /// What asking does when it has looked and found no conversation: makes it in a piece of work of
    /// its own, so that the same person asking from two pages in the same moment still has one.
    /// </summary>
    public virtual async Task<SupportConversation> MakeAsync(Asker asker)
    {
        using (CurrentTenant.Change(null))
        {
            try
            {
                using var work = _work.Begin(requiresNew: true);
                await _conversations.InsertAsync(new SupportConversation(GuidGenerator.Create(), asker), autoSave: true);
                await work.CompleteAsync();
            }
            catch (Exception)
            {
                if (await FindAsync(asker.TenantId, asker.UserId) == null)
                {
                    throw;
                }
            }

            return await FindAsync(asker.TenantId, asker.UserId) ?? throw new EntityNotFoundException(typeof(SupportConversation));
        }
    }

    /// <summary>
    /// The first name an answer is shown under: the account's name up to its first space; without a
    /// name, the sign-in name up to its first "@" or ".", with a capital. Never empty.
    /// </summary>
    public static string FirstName(string? name, string userName)
    {
        var first = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrEmpty(first))
        {
            return first;
        }

        var start = (userName ?? "").Split('@', '.')[0].Trim();
        return start.Length == 0 ? "Support" : char.ToUpper(start[0], CultureInfo.InvariantCulture) + start[1..].ToLowerInvariant();
    }

    private async Task<SupportConversation?> FindAsync(Guid tenantId, Guid userId) =>
        await _conversations.FirstOrDefaultAsync(x => x.CustomerTenantId == tenantId && x.CustomerUserId == userId);
}
