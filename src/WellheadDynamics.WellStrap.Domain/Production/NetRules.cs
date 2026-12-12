using System;
using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.Production;

/// <summary>A completion's share of what it makes, as fractions from 0 to 1. Any may be missing.</summary>
public record Interests(decimal? Working, decimal? NetOil, decimal? NetGas);

/// <summary>Oil and water in barrels and gas in MCF: a day's production, a target, or a sum of either.</summary>
public record Volumes(decimal? Oil, decimal? Water, decimal? Gas)
{
    public static readonly Volumes None = new(null, null, null);
    public static readonly Volumes Zero = new(0, 0, 0);
}

/// <summary>
/// One day of a completion: what it was allocated, what was expected of it that day, if anything was,
/// and the interests it had that day. With no interests given the day's net figures are blank.
/// </summary>
public record DayFigures(Volumes Gross, Volumes? Target, Interests? Interests = null);

/// <summary>
/// A completion's days added up. <see cref="Targeted"/> is the production of the days that had a target,
/// product by product: it is what is set against <see cref="Target"/>, so the two always cover the same days.
/// </summary>
public record PeriodFigures(
    Volumes Gross, Volumes Net, Volumes Target, Volumes NetTarget, Volumes Targeted, Volumes NetTargeted, int Days, int DaysWithoutTarget)
{
    /// <summary>
    /// Each interest as it was on the last day of the period that had it. An interest that is missing
    /// here was entered on no day of the period, so its net figure is blank and not nothing.
    /// </summary>
    public Interests Known { get; init; } = InterestRules.None;

    /// <summary>How many of the counted days had at least one of the three interests missing.</summary>
    public int DaysMissingInterest { get; init; }
}

/// <summary>
/// The arithmetic of net volumes and targets, in one place so that a screen and a report cannot
/// disagree. Nothing here rounds: a caller rounds a sum once, for show.
/// </summary>
public static class NetRules
{
    /// <summary>
    /// Oil by the net oil interest, gas by the net gas interest, water by the working interest. A
    /// figure whose interest is missing is missing: never nothing, and never the gross figure.
    /// </summary>
    public static Volumes Net(Volumes gross, Interests interests) =>
        new(gross.Oil * interests.NetOil, gross.Water * interests.Working, gross.Gas * interests.NetGas);

    /// <summary>
    /// What a completion was expected to make on a day. The target that covers the day stands whatever
    /// the status, so a well that is down shows a shortfall. With no target, nothing is expected of a
    /// completion that is not producing, and nothing is known of one that is.
    /// </summary>
    public static Volumes? DayTarget(Volumes? covering, bool isProducing) => covering ?? (isProducing ? null : Volumes.Zero);

    /// <summary>Adds days up. A blank day adds nothing; a figure that is blank on every day stays blank.</summary>
    public static Volumes Sum(IEnumerable<Volumes?> days)
    {
        var list = days.Where(x => x != null).Select(x => x!).ToList();
        decimal? Of(Func<Volumes, decimal?> figure) => list.Any(x => figure(x) != null) ? list.Sum(figure) : null;
        return new Volumes(Of(x => x.Oil), Of(x => x.Water), Of(x => x.Gas));
    }

    /// <summary>Production less target, and production as a percentage of target to one decimal.</summary>
    public static (decimal? Difference, decimal? Percent) Against(decimal? production, decimal? target)
    {
        if (production == null || target == null)
        {
            return (null, null);
        }

        return (production - target, target == 0 ? null : Math.Round(production.Value / target.Value * 100, 1, MidpointRounding.AwayFromZero));
    }

    /// <summary>Which interests have not been entered, in words, or null when all three have.</summary>
    public static string? MissingInterests(Interests interests)
    {
        var missing = new[] { (interests.Working, "working"), (interests.NetOil, "net oil"), (interests.NetGas, "net gas") }
            .Where(x => x.Item1 == null).Select(x => x.Item2).ToList();
        return missing.Count switch
        {
            0 => null,
            1 => missing[0],
            _ => string.Join(", ", missing.Take(missing.Count - 1)) + " and " + missing[^1]
        };
    }

    /// <summary>
    /// Adds a completion's days up, gross and net, each day's net by the interests it had that day. A
    /// product's target counts only on days that product was allocated, and its production is set
    /// against the target only on days that had one, so a difference never compares different days. A
    /// day counts when anything was allocated on it.
    /// </summary>
    public static PeriodFigures Period(IEnumerable<DayFigures> days)
    {
        var list = days.ToList();
        Interests Of(DayFigures day) => day.Interests ?? InterestRules.None;
        var matched = list.Select(x => (
            Interests: Of(x),
            Target: new Volumes(Both(x.Target?.Oil, x.Gross.Oil), Both(x.Target?.Water, x.Gross.Water), Both(x.Target?.Gas, x.Gross.Gas)),
            Made: new Volumes(Both(x.Gross.Oil, x.Target?.Oil), Both(x.Gross.Water, x.Target?.Water), Both(x.Gross.Gas, x.Target?.Gas)))).ToList();
        var counted = list.Where(x => x.Gross.Oil != null || x.Gross.Water != null || x.Gross.Gas != null).ToList();
        return new PeriodFigures(
            Sum(list.Select(x => x.Gross)),
            Sum(list.Select(x => Net(x.Gross, Of(x)))),
            Sum(matched.Select(x => x.Target)),
            Sum(matched.Select(x => Net(x.Target, x.Interests))),
            Sum(matched.Select(x => x.Made)),
            Sum(matched.Select(x => Net(x.Made, x.Interests))),
            counted.Count,
            counted.Count(x => x.Target == null))
        {
            Known = new Interests(
                list.Select(x => Of(x).Working).LastOrDefault(x => x != null),
                list.Select(x => Of(x).NetOil).LastOrDefault(x => x != null),
                list.Select(x => Of(x).NetGas).LastOrDefault(x => x != null)),
            DaysMissingInterest = counted.Count(x => MissingInterests(Of(x)) != null)
        };
    }

    /// <summary>The same with one set of interests for every day.</summary>
    public static PeriodFigures Period(IEnumerable<DayFigures> days, Interests interests) =>
        Period(days.Select(x => x with { Interests = interests }));

    /// <summary>The first figure, when the second is there too.</summary>
    private static decimal? Both(decimal? figure, decimal? other) => other == null ? null : figure;

    /// <summary>
    /// A net sum for show. It is blank only when its interest is missing: a product that was never
    /// allocated totals to nothing gross, and with an interest it is nothing net as well.
    /// </summary>
    public static decimal? NetTotal(decimal? net, decimal? interest) => interest == null ? null : Round2(net ?? 0);

    /// <summary>To two decimals for show, halves away from zero.</summary>
    public static decimal? Round2(decimal? value) => value == null ? null : Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);
}
