using System;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>What a scheduled mail carries.</summary>
public enum ScheduledMailKind
{
    /// <summary>The Today page, as its owner would see it at that moment.</summary>
    Today = 0,

    /// <summary>One report, with the choices it was scheduled with.</summary>
    Report = 1
}

public enum MailFrequency
{
    Daily = 0,
    Weekly = 1,

    /// <summary>On the 1st.</summary>
    Monthly = 2
}

/// <summary>The days of the week a mail goes on. A weekly mail has exactly one.</summary>
[Flags]
public enum MailDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Every = Weekdays | Saturday | Sunday
}

/// <summary>What became of one attempt to send.</summary>
public enum MailOutcome
{
    Sent = 0,

    /// <summary>Sent more than a quarter of an hour after it was due, because the site was not running.</summary>
    SentLate = 1,

    NotSent = 2,

    /// <summary>Due so long ago by the time the site was running that it was not worth sending.</summary>
    Missed = 3,

    /// <summary>A Today with nothing to show, whose owner asked not to be sent those.</summary>
    SkippedEmpty = 4
}
