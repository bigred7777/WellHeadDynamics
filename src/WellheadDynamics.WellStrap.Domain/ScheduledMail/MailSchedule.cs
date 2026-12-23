using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>
/// When a scheduled mail goes: every chosen day, weekly on one day, or monthly on the 1st, at an
/// hour. All times are a tenant's wall-clock time, with no zone on them; the zone is given so that
/// the two days a year the clocks change come out right.
/// </summary>
public record MailSchedule(MailFrequency Frequency, int Hour, MailDays Days)
{
    /// <summary>A slot is looked for no further back or forward than this.</summary>
    private const int DaysLooked = 40;

    private static readonly (MailDays Day, string Short, string Long)[] Names =
    {
        (MailDays.Monday, "Mon", "Monday"), (MailDays.Tuesday, "Tue", "Tuesday"), (MailDays.Wednesday, "Wed", "Wednesday"),
        (MailDays.Thursday, "Thu", "Thursday"), (MailDays.Friday, "Fri", "Friday"), (MailDays.Saturday, "Sat", "Saturday"),
        (MailDays.Sunday, "Sun", "Sunday")
    };

    public static MailDays Of(DayOfWeek day) => day == DayOfWeek.Sunday ? MailDays.Sunday : (MailDays)(1 << ((int)day - 1));

    /// <summary>What is wrong with it, as the last part of an error code; null when nothing is.</summary>
    public string? Problem()
    {
        if (Hour is < 0 or > 23)
        {
            return "HourOutOfRange";
        }

        var days = Names.Count(x => Days.HasFlag(x.Day));
        return Frequency switch
        {
            MailFrequency.Daily when days == 0 => "NoDay",
            MailFrequency.Weekly when days == 0 => "NoDay",
            MailFrequency.Weekly when days > 1 => "OneDay",
            _ => null
        };
    }

    private bool GoesOn(DateTime date) => Frequency == MailFrequency.Monthly ? date.Day == 1 : Days.HasFlag(Of(date.DayOfWeek));

    /// <summary>
    /// The moment it is due on a date it goes on. An hour the clock skips that day is due at the
    /// next hour that exists; an hour the clock shows twice is still one moment on the wall.
    /// </summary>
    private DateTime SlotOn(DateTime date, TimeZoneInfo zone)
    {
        var slot = date.Date.AddHours(Hour);
        while (zone.IsInvalidTime(slot))
        {
            slot = slot.AddHours(1);
        }

        return slot;
    }

    /// <summary>The latest moment it was due at or before now; null when it never is.</summary>
    public DateTime? LatestSlot(DateTime localNow, TimeZoneInfo zone)
    {
        for (var back = 0; back <= DaysLooked; back++)
        {
            var date = localNow.Date.AddDays(-back);
            if (GoesOn(date) && SlotOn(date, zone) is var slot && slot <= localNow)
            {
                return slot;
            }
        }

        return null;
    }

    /// <summary>The first moment it is due after now; null when it never is.</summary>
    public DateTime? NextSlot(DateTime localNow, TimeZoneInfo zone)
    {
        for (var ahead = 0; ahead <= DaysLooked; ahead++)
        {
            var date = localNow.Date.AddDays(ahead);
            if (GoesOn(date) && SlotOn(date, zone) is var slot && slot > localNow)
            {
                return slot;
            }
        }

        return null;
    }

    /// <summary>6 as "6:00 AM". No clock is read: any day will do to put an hour into words.</summary>
    public static string HourInWords(int hour) => new DateTime(2000, 1, 1).AddHours(hour).ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>"Weekdays at 6:00 AM", "Weekly, Monday at 6:00 AM", "Monthly, on the 1st at 6:00 AM".</summary>
    public string InWords()
    {
        var at = $"at {HourInWords(Hour)}";
        var chosen = Names.Where(x => Days.HasFlag(x.Day)).ToList();
        switch (Frequency)
        {
            case MailFrequency.Monthly:
                return $"Monthly, on the 1st {at}";
            case MailFrequency.Weekly:
                return $"Weekly, {chosen.Select(x => x.Long).FirstOrDefault() ?? "no day"} {at}";
            default:
                if (Days == MailDays.Every)
                {
                    return $"Every day {at}";
                }

                if (Days == MailDays.Weekdays)
                {
                    return $"Weekdays {at}";
                }

                return $"{Listed(chosen.Select(x => x.Short).ToList())} {at}";
        }
    }

    private static string Listed(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "No day",
        1 => names[0],
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}"
    };
}
