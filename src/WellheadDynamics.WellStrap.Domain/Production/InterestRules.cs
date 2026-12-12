using System;
using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.Production;

/// <summary>A completion's interests from a day onwards, until its next entry.</summary>
public record InterestEntry(DateOnly From, Interests Interests);

/// <summary>
/// Which interests a completion had on a day. Every screen and report that works out a net figure
/// asks here, so none can use today's interests for a day in the past.
/// </summary>
public static class InterestRules
{
    /// <summary>No interests entered: every net figure is blank.</summary>
    public static readonly Interests None = new(null, null, null);

    /// <summary>The entry in force on the day: the one with the latest date on or before it. Null before the first.</summary>
    public static InterestEntry? InForce(IEnumerable<InterestEntry> entries, DateOnly day) =>
        entries.Where(x => x.From <= day).MaxBy(x => x.From);

    /// <summary>The interests on the day; <see cref="None"/> before the first entry.</summary>
    public static Interests On(IEnumerable<InterestEntry> entries, DateOnly day) => InForce(entries, day)?.Interests ?? None;

    /// <summary>
    /// The date of the earliest entry that takes effect inside the range, after its first day. An entry
    /// on the first day is what the range starts with, not a change within it.
    /// </summary>
    public static DateOnly? FirstChangeWithin(IEnumerable<InterestEntry> entries, DateOnly from, DateOnly to)
    {
        var inside = entries.Where(x => x.From > from && x.From <= to).Select(x => x.From).ToList();
        return inside.Count == 0 ? null : inside.Min();
    }
}
