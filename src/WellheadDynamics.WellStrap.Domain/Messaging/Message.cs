using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>One message of a conversation. Once sent it is never changed or removed.</summary>
public class Message : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid SenderId { get; private set; }
    public string Text { get; private set; } = null!;
    public DateTime SentUtc { get; private set; }

    protected Message()
    {
    }

    public Message(Guid id, Conversation conversation, Guid senderId, string text, DateTime sentUtc) : base(id)
    {
        TenantId = conversation.TenantId;
        ConversationId = conversation.Id;
        SenderId = senderId;
        Text = text;
        SentUtc = sentUtc;
    }
}
