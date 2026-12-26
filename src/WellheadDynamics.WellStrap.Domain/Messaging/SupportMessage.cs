using System;
using Volo.Abp.Domain.Entities;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>One message between a person and support. Once sent it is never changed or removed.</summary>
public class SupportMessage : Entity<Guid>
{
    public Guid ConversationId { get; private set; }

    /// <summary>True for an answer; false for what the person wrote.</summary>
    public bool FromSupport { get; private set; }

    /// <summary>The tenant's person, or the host user who answered.</summary>
    public Guid SenderId { get; private set; }

    /// <summary>For an answer, the first name it is shown under. The person is never given more of who answered than this.</summary>
    public string? SenderFirstName { get; private set; }

    public string Text { get; private set; } = null!;
    public DateTime SentUtc { get; private set; }

    protected SupportMessage()
    {
    }

    public SupportMessage(Guid id, Guid conversationId, bool fromSupport, Guid senderId, string? senderFirstName, string text, DateTime sentUtc) : base(id)
    {
        ConversationId = conversationId;
        FromSupport = fromSupport;
        SenderId = senderId;
        SenderFirstName = senderFirstName;
        Text = text;
        SentUtc = sentUtc;
    }
}
