using System;
using Volo.Abp.Domain.Entities;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>Who is writing to support, as their tenant knows them at that moment.</summary>
public record Asker(Guid TenantId, Guid UserId, string Name, string Organization, string RolesText, string Address);

/// <summary>
/// What one person of a tenant and support have written to each other. A person has one. It is kept
/// with the host and belongs to no tenant, because both sides read it: so it is always read and
/// written with the host as the current tenant, and the person's tenant is a plain column here.
/// </summary>
public class SupportConversation : Entity<Guid>
{
    public Guid CustomerTenantId { get; private set; }
    public Guid CustomerUserId { get; private set; }

    /// <summary>The person as last seen, so that support knows who asked even after they are gone.</summary>
    public string PersonName { get; private set; } = null!;

    public string OrganizationName { get; private set; } = null!;
    public string RolesText { get; private set; } = null!;
    public string Address { get; private set; } = null!;

    public DateTime? PersonReadThroughUtc { get; private set; }
    public DateTime? LastMessageUtc { get; private set; }

    /// <summary>When the oldest message not yet answered was sent; null when support wrote last.</summary>
    public DateTime? WaitingSinceUtc { get; private set; }

    protected SupportConversation()
    {
    }

    public SupportConversation(Guid id, Asker asker) : base(id)
    {
        CustomerTenantId = asker.TenantId;
        CustomerUserId = asker.UserId;
        Seen(asker);
    }

    public void Seen(Asker asker)
    {
        PersonName = Cut(asker.Name);
        OrganizationName = Cut(asker.Organization);
        RolesText = Cut(asker.RolesText);
        Address = Cut(asker.Address);
    }

    public void Asked(DateTime utc)
    {
        WaitingSinceUtc ??= utc;
        ReadByPerson(utc);
        Last(utc);
    }

    public void Answered(DateTime utc)
    {
        WaitingSinceUtc = null;
        Last(utc);
    }

    /// <summary>Moves the person's mark forward; it never goes back.</summary>
    public void ReadByPerson(DateTime utc)
    {
        if (PersonReadThroughUtc == null || PersonReadThroughUtc < utc)
        {
            PersonReadThroughUtc = utc;
        }
    }

    private void Last(DateTime utc)
    {
        if (LastMessageUtc == null || LastMessageUtc < utc)
        {
            LastMessageUtc = utc;
        }
    }

    private static string Cut(string? text) =>
        (text ?? "").Length <= MessagingConsts.MaxNameLength ? text ?? "" : text![..MessagingConsts.MaxNameLength];
}
