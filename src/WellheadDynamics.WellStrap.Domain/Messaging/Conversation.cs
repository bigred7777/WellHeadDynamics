using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>
/// What two people of one tenant have written to each other. A pair has one, whichever of them began
/// it: the two are kept in a fixed order so the database can hold them to that. Each side's mark says
/// how far they have read. It carries no stamp against two writers at once on purpose: both people may
/// send in the same moment, and neither should be turned away for it.
/// </summary>
public class Conversation : Entity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public Guid LowUserId { get; private set; }
    public Guid HighUserId { get; private set; }
    public DateTime? LowReadThroughUtc { get; private set; }
    public DateTime? HighReadThroughUtc { get; private set; }
    public DateTime? LastMessageUtc { get; private set; }

    protected Conversation()
    {
    }

    public Conversation(Guid id, Guid? tenantId, Guid one, Guid other) : base(id)
    {
        TenantId = tenantId;
        (LowUserId, HighUserId) = Ordered(one, other);
    }

    /// <summary>The two in the order a conversation keeps them.</summary>
    public static (Guid Low, Guid High) Ordered(Guid one, Guid other) => one.CompareTo(other) <= 0 ? (one, other) : (other, one);

    public bool Has(Guid user) => user == LowUserId || user == HighUserId;

    public Guid Other(Guid user) => user == LowUserId ? HighUserId : user == HighUserId ? LowUserId : throw NotTheirs();

    public DateTime? ReadThrough(Guid user) => user == LowUserId ? LowReadThroughUtc : user == HighUserId ? HighReadThroughUtc : throw NotTheirs();

    /// <summary>Moves a person's mark forward; it never goes back.</summary>
    public void MarkRead(Guid user, DateTime utc)
    {
        var now = ReadThrough(user);
        if (now != null && now >= utc)
        {
            return;
        }

        if (user == LowUserId)
        {
            LowReadThroughUtc = utc;
        }
        else
        {
            HighReadThroughUtc = utc;
        }
    }

    /// <summary>Records a message of this person's: it is the last, and they have read up to it.</summary>
    public void Sent(Guid sender, DateTime utc)
    {
        MarkRead(sender, utc);
        if (LastMessageUtc == null || LastMessageUtc < utc)
        {
            LastMessageUtc = utc;
        }
    }

    private EntityNotFoundException NotTheirs() => new(typeof(Conversation), Id);
}
