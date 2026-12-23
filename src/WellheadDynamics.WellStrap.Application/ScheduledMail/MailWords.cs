using System;
using System.Globalization;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>The words the pages show for moments and outcomes.</summary>
public static class MailWords
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string Outcome(MailOutcome outcome) => outcome switch
    {
        MailOutcome.Sent => "Sent",
        MailOutcome.SentLate => "Sent late",
        MailOutcome.NotSent => "Not sent",
        MailOutcome.Missed => "Missed",
        _ => "Skipped"
    };

    /// <summary>"Thu, Dec 24 at 6:00 AM".</summary>
    public static string? Next(MailSchedule schedule, TenantNow now) =>
        schedule.NextSlot(now.Now, now.Zone)?.ToString("ddd, MMM d 'at' h:mm tt", Culture);

    /// <summary>"Wed, Dec 23 · 6:02 AM" on the tenant's wall clock.</summary>
    public static string At(DateTime utc, TenantNow now) => ZoneRules.ToWall(now.Zone, utc).ToString("ddd, MMM d · h:mm tt", Culture);

    /// <summary>"Dec 23 · Sent", "Dec 2 · Not sent: The account it belongs to is not active."</summary>
    public static string Last(MailSend send, TenantNow now)
    {
        var day = ZoneRules.ToWall(now.Zone, send.AtUtc).ToString("MMM d", Culture);
        var why = send.Outcome == MailOutcome.NotSent && !string.IsNullOrWhiteSpace(send.Note) ? $": {send.Note}" : "";
        return $"{day} · {Outcome(send.Outcome)}{why}";
    }
}
