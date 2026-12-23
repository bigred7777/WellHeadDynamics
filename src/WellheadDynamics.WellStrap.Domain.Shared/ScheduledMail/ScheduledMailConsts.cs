namespace WellheadDynamics.WellStrap.ScheduledMail;

public static class ScheduledMailConsts
{
    /// <summary>The most scheduled mails one person may have.</summary>
    public const int MaxPerUser = 20;

    /// <summary>A mail due longer ago than this when the site is next running is missed, not sent.</summary>
    public const int CatchUpHours = 12;

    /// <summary>Sent later than this after it was due, a mail is recorded as sent late.</summary>
    public const int LateMinutes = 15;

    /// <summary>A send that failed is tried once more, no sooner than this.</summary>
    public const int RetryAfterMinutes = 60;

    /// <summary>The most lines of a report put into a message.</summary>
    public const int ReportLines = 50;

    public const int RecordDaysShown = 30;
    public const int RecordDaysKept = 90;
    public const int DefaultHour = 6;
    public const int MaxNoteLength = 200;
    public const int MaxWhatLength = 128;
    public const int MaxReportKeyLength = 64;
    public const int MaxOptionLength = 64;
}
