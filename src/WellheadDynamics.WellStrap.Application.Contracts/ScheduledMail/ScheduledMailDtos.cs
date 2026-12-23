using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>One thing a person has asked to be mailed, in the words the page shows.</summary>
public class ScheduledMailDto
{
    public Guid Id { get; set; }
    public ScheduledMailKind Kind { get; set; }
    public string? ReportKey { get; set; }

    /// <summary>"Today", or the report's title.</summary>
    public string What { get; set; } = null!;

    /// <summary>What a report is narrowed to: "Lease: Arroyo State · Net". Null when it is not narrowed.</summary>
    public string? ChoicesText { get; set; }

    /// <summary>"Weekdays at 6:00 AM".</summary>
    public string WhenText { get; set; } = null!;

    /// <summary>For a report: "Covers the seven days before the day it is sent."</summary>
    public string? CoversText { get; set; }

    /// <summary>"Thu, Dec 24 at 6:00 AM" by the tenant's clock; null when it is never due.</summary>
    public string? NextText { get; set; }

    public MailFrequency Frequency { get; set; }
    public int Hour { get; set; }
    public MailDays Days { get; set; }
    public bool SkipEmpty { get; set; }
}

public class ChangeScheduledMailDto
{
    public MailFrequency Frequency { get; set; }
    public int Hour { get; set; }
    public MailDays Days { get; set; }
    public bool SkipEmpty { get; set; }
}

/// <summary>What to mail and when. A report keeps its choices and not its dates.</summary>
public class SaveScheduledMailDto : ChangeScheduledMailDto
{
    public ScheduledMailKind Kind { get; set; }

    [StringLength(ScheduledMailConsts.MaxReportKeyLength)]
    public string? ReportKey { get; set; }

    public Guid? OperatorId { get; set; }
    public Guid? LeaseId { get; set; }
    public Guid? BatteryId { get; set; }
    public Guid? RouteId { get; set; }
    public Guid? ForemanId { get; set; }
    public Guid? SuperintendentId { get; set; }
    public Guid? WellId { get; set; }
    public Guid? RecordId { get; set; }

    [StringLength(ScheduledMailConsts.MaxOptionLength)]
    public string? Option { get; set; }
}

/// <summary>One line of the record of what was sent.</summary>
public class MailSendDto
{
    public Guid Id { get; set; }

    /// <summary>"Wed, Dec 23 · 6:02 AM" by the tenant's clock.</summary>
    public string AtText { get; set; } = null!;

    public string What { get; set; } = null!;
    public MailOutcome Outcome { get; set; }

    /// <summary>"Sent", "Sent late", "Not sent", "Missed", "Skipped".</summary>
    public string OutcomeText { get; set; } = null!;

    public string? Note { get; set; }
}

public class MyMailDto
{
    /// <summary>False when this site has no way of sending mail: nothing is sent to anyone.</summary>
    public bool MailIsSetUp { get; set; }

    /// <summary>False when the organization has scheduled mail switched off.</summary>
    public bool SwitchIsOn { get; set; }

    /// <summary>Where it goes: the address on the person's account.</summary>
    public string Address { get; set; } = "";

    public string Organization { get; set; } = "";

    /// <summary>The tenant's time zone as the Setup page names it: "Central (Chicago)".</summary>
    public string ZoneText { get; set; } = "";

    /// <summary>The most one person may have.</summary>
    public int Max { get; set; }

    public List<ScheduledMailDto> Scheduled { get; set; } = new();

    /// <summary>The last thirty days, newest first.</summary>
    public List<MailSendDto> Sent { get; set; } = new();
}

/// <summary>One scheduled mail as whoever holds Setup sees it: whose, what and when. Never what it says.</summary>
public class EveryonesMailDto
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = null!;
    public bool UserIsActive { get; set; }
    public string What { get; set; } = null!;
    public string WhenText { get; set; } = null!;

    /// <summary>"Dec 23 · Sent"; null when nothing has become of it yet.</summary>
    public string? LastText { get; set; }
}

public class ScheduledMailAdminDto
{
    public bool IsOn { get; set; }
    public bool MailIsSetUp { get; set; }
    public List<EveryonesMailDto> Everyone { get; set; } = new();
}

public class SetScheduledMailDto
{
    public bool On { get; set; }
}
