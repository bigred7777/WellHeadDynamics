using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>One line of the record: what became of one scheduled mail at one time.</summary>
public class MailSend : CreationAuditedEntity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public Guid ScheduledMailId { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>"Today", or the report's title when it was sent.</summary>
    public string What { get; private set; } = null!;

    /// <summary>When it was due, on the tenant's wall clock; null when it was sent by hand.</summary>
    public DateTime? Slot { get; private set; }

    public DateTime AtUtc { get; private set; }
    public MailOutcome Outcome { get; private set; }

    /// <summary>What it carried ("25 things across 212 wells"), or why it was not sent.</summary>
    public string? Note { get; private set; }

    protected MailSend()
    {
    }

    public MailSend(Guid id, ScheduledMailing mail, string what, DateTime? slot, DateTime atUtc, MailOutcome outcome, string? note) : base(id)
    {
        TenantId = mail.TenantId;
        ScheduledMailId = mail.Id;
        UserId = mail.UserId;
        What = Cut(what, ScheduledMailConsts.MaxWhatLength)!;
        Slot = slot;
        AtUtc = atUtc;
        Outcome = outcome;
        Note = Cut(note, ScheduledMailConsts.MaxNoteLength);
    }

    private static string? Cut(string? text, int length) => text == null || text.Length <= length ? text : text[..length];
}
