using System;
using System.Collections.Generic;
using System.Linq;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>
/// Plans two years of well events for the demo wells, so the Events page, a well's Events tab, the
/// downtime reports and the allocation of a part-day have something to show: short outages, rig jobs
/// with a daily log and a failure record, a handful of part-day outages in the last month, and six
/// wells that are down now. Everything is worked out from the wells' names; nothing is random, and
/// every name is made up.
/// The first lease is left alone for the last hundred days: its wells each show one allocation case,
/// and downtime there would muddy them. Its well 5 gets one rod job, well before that.
/// </summary>
public static class DemoEventPlanBuilder
{
    /// <summary>About how many past events the whole tenant gets, however many wells it has.</summary>
    private const int Target = 260;

    public const string RodJobCase = "5";
    public const int RodJobDaysAgo = 150;

    /// <summary>
    /// Why a well goes down, with what failed and its cause as entries of the tenant's two starter
    /// lists (either may be left unsaid), and what the crew wrote that they found.
    /// </summary>
    private static readonly (string Reason, WellEventCategory Category, string? Failed, string? Cause, string Found)[] Kinds =
    {
        ("Rod part", WellEventCategory.Subsurface, "Rods", "Corrosion", "3/4 in sucker rod, body break"),
        ("Electrical", WellEventCategory.Surface, "Electrical", null, "breaker tripped"),
        ("Tubing leak", WellEventCategory.Subsurface, "Tubing", "Wear", "tubing joint, split"),
        ("Flowline leak", WellEventCategory.Surface, "Flowline", "Corrosion", "pinhole in the flowline"),
        ("Pump change", WellEventCategory.Subsurface, "Pump", "Wear", "insert pump, worn barrel"),
        ("Polished rod or stuffing box", WellEventCategory.Surface, "Polished rod", "Wear", "scored polished rod"),
        ("Stuck pump", WellEventCategory.Subsurface, "Pump", "Sand or solids", "insert pump, stuck"),
        ("Pumping unit repair", WellEventCategory.Surface, "Pumping unit", null, "worn wrist pin bearing"),
        ("Hole in casing", WellEventCategory.Subsurface, null, "Corrosion", "hole in the production casing")
    };

    private static readonly decimal[] Durations = { 3, 5.5m, 8, 20, 30, 52, 76, 120 };
    private static readonly string[] Contractors = { "Llano Well Service", "Caprock Rig Co.", "High Plains Pulling" };

    /// <summary>How long ago each of the six wells that are down now went down, in minutes, with why and how far along.</summary>
    private static readonly (int Minutes, string Reason, string? Status)[] DownNow =
    {
        (664 * 60, "Hole in casing", "Waiting on orders"), (152 * 60, "Tubing leak", "Waiting on rig"), (33 * 60 + 30, "Rod part", "Waiting on rig"),
        (16 * 60 + 40, "Pumping unit repair", "In progress"), (11 * 60, "Flowline leak", "In progress"), (2 * 60 + 15, "Electrical", null)
    };

    public static DemoEventPlan Build(DemoDataPlan wells, DateTime now)
    {
        now = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        var today = now.Date;
        var events = new List<DemoEvent>();

        var producers = wells.Leases
            .SelectMany(lease => lease.Wells.Select(well => (Lease: lease.Name, Well: well)))
            .Where(x => IsProducing(x.Well))
            .ToList();
        var elsewhere = producers.Where(x => x.Lease != DemoDataPlanBuilder.CaseLease).ToList();
        var perWell = Math.Max(1, Target / Math.Max(1, producers.Count));

        foreach (var (lease, well) in producers)
        {
            var onCaseLease = lease == DemoDataPlanBuilder.CaseLease;
            if (onCaseLease && well.WellNumber == RodJobCase)
            {
                continue;
            }

            var h = Hash(lease + "#" + well.WellNumber);
            var count = perWell + h % 2;
            for (var k = 0; k < count; k++)
            {
                // The first lease's cases play out over the last hundred days; nothing there is that recent.
                var daysAgo = onCaseLease ? 110 + (h + k * 197) % 610 : 35 + (h + k * 197) % 685;
                var from = today.AddDays(-daysAgo).AddHours(6 + (h + k) % 12).AddMinutes(h % 4 * 15);
                var kind = Kinds[(h + k * 3) % Kinds.Length];
                events.Add(Past(lease, well, kind, from, Durations[(h + k) % Durations.Length], h + k));
            }
        }

        // Part of a day, lately: these are the ones whose effect on a day's shares can be seen on the Production pages.
        foreach (var (lease, well) in elsewhere.Where((_, i) => i % 5 == 1).Take(8))
        {
            var h = Hash(lease + "#" + well.WellNumber);
            var from = today.AddDays(-(2 + h % 26)).AddHours(7 + h % 4);
            events.Add(Past(lease, well, Kinds[h % 2 == 0 ? 1 : 3], from, 3 + h % 7, h));
        }

        // Down now, from a couple of hours to a few weeks.
        for (var k = 0; k < DownNow.Length && elsewhere.Count >= DownNow.Length; k++)
        {
            var (lease, well) = elsewhere[elsewhere.Count * (2 * k + 1) / (2 * DownNow.Length)];
            var (minutes, reason, status) = DownNow[k];
            var kind = Kinds.First(x => x.Reason == reason);
            events.Add(new DemoEvent(
                lease, well.WellNumber, kind.Category, reason, reason, status, now.AddMinutes(-minutes), null, null, null, null, null, null, null,
                k == 0 ? "Pressure on the surface casing. Evaluating a squeeze against plugging back." : null, new List<DemoEventDay>()));
        }

        var rodJob = wells.Leases.FirstOrDefault(x => x.Name == DemoDataPlanBuilder.CaseLease)?.Wells.FirstOrDefault(x => x.WellNumber == RodJobCase);
        if (rodJob != null)
        {
            events.Add(Past(DemoDataPlanBuilder.CaseLease, rodJob, Kinds[0], today.AddDays(-RodJobDaysAgo).AddHours(14).AddMinutes(30), 66.75m, 2));
        }

        return new DemoEventPlan(events);
    }

    /// <summary>An event that is over. A subsurface one that lasted more than a day is a rig job, with a log and a failure record.</summary>
    private static DemoEvent Past(
        string lease, DemoWell well, (string Reason, WellEventCategory Category, string? Failed, string? Cause, string Found) kind, DateTime from, decimal hours, int h)
    {
        var to = from.AddMinutes((double)(hours * 60));
        var isJob = kind.Category == WellEventCategory.Subsurface && hours >= 30;
        if (!isJob)
        {
            return new DemoEvent(
                lease, well.WellNumber, kind.Category, kind.Reason, kind.Reason, "Complete", from, to, null, null, null, kind.Failed, kind.Cause, null, null,
                new List<DemoEventDay>());
        }

        var first = DateOnly.FromDateTime(from);
        var last = DateOnly.FromDateTime(to);
        var days = new List<DemoEventDay> { new(first, 6, $"Found well down. {kind.Reason} suspected. Called for a rig.") };
        if (last.DayNumber - first.DayNumber >= 2)
        {
            days.Add(new DemoEventDay(first.AddDays(1), 9.5m, $"Rigged up. Pulled rods and pump. Found: {kind.Found}."));
        }

        days.Add(new DemoEventDay(last, 4, "Ran back in, spaced out and hung on. Loaded and tested tubing. Rigged down; well pumping."));
        var deepest = well.Wellbores.Max(x => x.TotalDepth);
        return new DemoEvent(
            lease, well.WellNumber, kind.Category, kind.Reason, kind.Reason, "Complete", from, to, first, last,
            $"{Contractors[h % Contractors.Length]}, rig {1 + h % 9}", kind.Failed, kind.Cause,
            deepest == null ? null : Math.Round(deepest.Value * (35 + h % 50) / 100), null, days);
    }

    /// <summary>A well goes down only if it is making something: its first completion is active and an oil or gas producer today.</summary>
    private static bool IsProducing(DemoWell well)
    {
        var last = well.Wellbores.SelectMany(x => x.Completions).FirstOrDefault()?.Assignments.OrderBy(x => x.EffectiveDate).LastOrDefault();
        return last is { StatusCode: "A", ClassCode: "OIL" or "GAS" };
    }

    /// <summary>The same number for the same name on every machine and every run.</summary>
    private static int Hash(string text)
    {
        unchecked
        {
            var hash = 2166136261;
            foreach (var c in text)
            {
                hash = (hash ^ c) * 16777619;
            }

            return (int)(hash % 100003);
        }
    }
}
