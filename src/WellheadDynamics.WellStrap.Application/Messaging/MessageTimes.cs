using System;
using System.Globalization;

namespace WellheadDynamics.WellStrap.Messaging;

/// <summary>How a moment is said beside a message, by one clock.</summary>
public sealed class MessageTimes
{
    /// <summary>How long a date goes without its year.</summary>
    private const int DaysWithoutYear = 180;

    private readonly TimeZoneInfo _zone;
    private readonly DateOnly _today;

    public MessageTimes(TimeZoneInfo zone, DateTime nowUtc)
    {
        _zone = zone;
        _today = DateOnly.FromDateTime(Wall(nowUtc));
    }

    private DateTime Wall(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    /// <summary>"9:42 AM".</summary>
    public string Time(DateTime utc) => Wall(utc).ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>The line that divides one day's messages from the next: "Today", "Yesterday", "Monday, December 21".</summary>
    public string Day(DateTime utc)
    {
        var wall = Wall(utc);
        var ago = _today.DayNumber - DateOnly.FromDateTime(wall).DayNumber;
        return ago switch
        {
            0 => "Today",
            1 => "Yesterday",
            _ => wall.ToString(Math.Abs(ago) <= DaysWithoutYear ? "dddd, MMMM d" : "dddd, MMMM d, yyyy", CultureInfo.InvariantCulture)
        };
    }

    /// <summary>Beside a conversation in a list: the time today, the weekday this past week, otherwise the date.</summary>
    public string Short(DateTime utc)
    {
        var wall = Wall(utc);
        var ago = _today.DayNumber - DateOnly.FromDateTime(wall).DayNumber;
        return ago switch
        {
            0 => Time(utc),
            > 0 and < 7 => wall.ToString("ddd", CultureInfo.InvariantCulture),
            _ => wall.ToString(Math.Abs(ago) <= DaysWithoutYear ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture)
        };
    }

    /// <summary>The start of a message, on one line.</summary>
    public static string Preview(string text)
    {
        var line = string.Join(' ', text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return line.Length <= MessagingConsts.PreviewLength ? line : line[..MessagingConsts.PreviewLength] + "…";
    }
}
