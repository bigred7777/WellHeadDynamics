using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>
/// The rules of writing to another person of the tenant: what a message may be, how fast, and that a
/// pair has one conversation. Who may be written to is the caller's to decide; this knows only ids.
/// </summary>
public class ConversationManager : DomainService
{
    /// <summary>The moment, from the one clock the product reads.</summary>
    private WellheadDynamics.WellStrap.Timing.TenantClock TenantClock => LazyServiceProvider.LazyGetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>();

    private readonly IRepository<Conversation, Guid> _conversations;
    private readonly IRepository<Message, Guid> _messages;
    private readonly SendingLimit _limit;
    private readonly IUnitOfWorkManager _work;

    public ConversationManager(IRepository<Conversation, Guid> conversations, IRepository<Message, Guid> messages, SendingLimit limit, IUnitOfWorkManager work)
    {
        _conversations = conversations;
        _messages = messages;
        _limit = limit;
        _work = work;
    }

    public virtual async Task<Message> SendAsync(Guid from, Guid to, string text)
    {
        var clean = MessageText.Checked(text);
        if (from == to)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Messages.ToYourself);
        }

        await _limit.CheckAsync(from);

        var conversation = await StartAsync(from, to);
        var message = new Message(GuidGenerator.Create(), conversation, from, clean, MessageText.After(conversation.LastMessageUtc, (await TenantClock.NowAsync()).Utc));
        await _messages.InsertAsync(message, autoSave: true);
        conversation.Sent(from, message.SentUtc);
        await _conversations.UpdateAsync(conversation, autoSave: true);
        return message;
    }

    /// <summary>The conversation of these two, made if they have none.</summary>
    public virtual async Task<Conversation> StartAsync(Guid one, Guid other)
    {
        return await FindAsync(one, other) ?? await MakeAsync(one, other);
    }

    public virtual async Task<Conversation?> FindAsync(Guid one, Guid other)
    {
        var (low, high) = Conversation.Ordered(one, other);
        return await _conversations.FirstOrDefaultAsync(x => x.LowUserId == low && x.HighUserId == high);
    }

    /// <summary>A conversation by its id, for one of its two people. For anyone else it is not there.</summary>
    public virtual async Task<Conversation> MineAsync(Guid conversationId, Guid user)
    {
        var conversation = await _conversations.FindAsync(conversationId);
        return conversation != null && conversation.Has(user) ? conversation : throw new EntityNotFoundException(typeof(Conversation), conversationId);
    }

    /// <summary>
    /// What <see cref="StartAsync"/> does when it has looked and found none.
    /// Makes the pair's conversation in a piece of work of its own, so that losing to the other person
    /// starting it in the same moment costs nothing: the database refuses the second, and the first is used.
    /// </summary>
    public virtual async Task<Conversation> MakeAsync(Guid one, Guid other)
    {
        try
        {
            using var work = _work.Begin(requiresNew: true);
            await _conversations.InsertAsync(new Conversation(GuidGenerator.Create(), CurrentTenant.Id, one, other), autoSave: true);
            await work.CompleteAsync();
        }
        catch (Exception)
        {
            if (await FindAsync(one, other) == null)
            {
                throw;
            }
        }

        return await FindAsync(one, other) ?? throw new EntityNotFoundException(typeof(Conversation));
    }
}
