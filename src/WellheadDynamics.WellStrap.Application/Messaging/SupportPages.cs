using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Reads a support conversation's messages a page at a time, the same way for the person and for support.</summary>
public class SupportPages : ITransientDependency
{
    /// <summary>The most that "what is new" hands over at once.</summary>
    private const int MaxNew = 200;

    /// <summary>How far before the last message seen "what is new" looks again, for two sent in the same moment.</summary>
    private static readonly TimeSpan LookBack = TimeSpan.FromSeconds(10);

    private readonly IRepository<SupportMessage, Guid> _messages;
    private readonly IAsyncQueryableExecuter _run;

    public SupportPages(IRepository<SupportMessage, Guid> messages, IAsyncQueryableExecuter run)
    {
        _messages = messages;
        _run = run;
    }

    /// <summary>The latest page, or the page before one of the conversation's messages; oldest first.</summary>
    public virtual async Task<(List<SupportMessage> Shown, bool HasEarlier)> PageAsync(Guid conversationId, Guid? before)
    {
        var query = (await _messages.GetQueryableAsync()).Where(x => x.ConversationId == conversationId);
        if (before != null)
        {
            var cursor = (await CursorAsync(conversationId, before.Value)).SentUtc;
            query = query.Where(x => x.SentUtc < cursor);
        }

        var page = await _run.ToListAsync(query.OrderByDescending(x => x.SentUtc).Take(MessagingConsts.PageSize + 1));
        return (page.Take(MessagingConsts.PageSize).OrderBy(x => x.SentUtc).ToList(), page.Count > MessagingConsts.PageSize);
    }

    /// <summary>What came after one of the conversation's messages, and the few seconds before it; oldest first.</summary>
    public virtual async Task<List<SupportMessage>> NewAsync(Guid conversationId, Guid? after)
    {
        if (after == null)
        {
            return (await PageAsync(conversationId, null)).Shown;
        }

        var from = (await CursorAsync(conversationId, after.Value)).SentUtc - LookBack;
        var query = (await _messages.GetQueryableAsync())
            .Where(x => x.ConversationId == conversationId && x.SentUtc > from && x.Id != after.Value)
            .OrderByDescending(x => x.SentUtc).Take(MaxNew);
        return (await _run.ToListAsync(query)).OrderBy(x => x.SentUtc).ToList();
    }

    /// <summary>A message of this conversation; one of any other is not there.</summary>
    private async Task<SupportMessage> CursorAsync(Guid conversationId, Guid messageId)
    {
        var message = await _messages.FindAsync(messageId);
        return message != null && message.ConversationId == conversationId ? message : throw new EntityNotFoundException(typeof(SupportMessage), messageId);
    }
}
