using System;
using Volo.Abp.Domain.Entities;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>How far one support person has read one conversation. Each has their own.</summary>
public class SupportRead : Entity<Guid>
{
    public Guid ConversationId { get; private set; }
    public Guid HostUserId { get; private set; }
    public DateTime ReadThroughUtc { get; private set; }

    protected SupportRead()
    {
    }

    public SupportRead(Guid id, Guid conversationId, Guid hostUserId, DateTime readThroughUtc) : base(id)
    {
        ConversationId = conversationId;
        HostUserId = hostUserId;
        ReadThroughUtc = readThroughUtc;
    }

    /// <summary>Moves the mark forward; it never goes back. True when it moved.</summary>
    public bool Through(DateTime utc)
    {
        if (ReadThroughUtc >= utc)
        {
            return false;
        }

        ReadThroughUtc = utc;
        return true;
    }
}
