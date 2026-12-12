using System;
using System.Collections.Generic;
using System.Linq;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>
/// Builds the demo data plan. Every name is invented. The proportions (wells per lease, the mix of
/// statuses, classes and lift types, how many wells have coordinates) follow the shape of a real
/// operator's data without taking anything from it. The same plan is built every time.
/// </summary>
public static class DemoDataPlanBuilder
{
    public const string OperatorName = "Caprock Ridge Energy";
    public const string CaseLease = "Mesa Verde Unit";
    public const string CommentPrefix = "Demo data.";
    public const int WellCount = 300;

    private const int Seed = 20261207;

    private static readonly (string State, string StateCode, string County, string CountyCode, decimal Lat, decimal Lon, int Elevation)[] Areas =
    {
        ("TX", "42", "Andrews", "003", 32.30m, -102.60m, 3150),
        ("TX", "42", "Ector", "135", 31.87m, -102.54m, 2950),
        ("TX", "42", "Midland", "329", 31.87m, -102.03m, 2800),
        ("TX", "42", "Howard", "227", 32.30m, -101.43m, 2550),
        ("TX", "42", "Martin", "317", 32.30m, -101.95m, 2750),
        ("NM", "30", "Eddy", "015", 32.47m, -104.30m, 3300),
        ("NM", "30", "Lea", "025", 32.80m, -103.41m, 3800),
        ("NM", "30", "Chaves", "005", 33.36m, -104.47m, 3900),
        ("WY", "49", "Campbell", "005", 44.25m, -105.55m, 4700),
        ("WY", "49", "Converse", "009", 42.97m, -105.51m, 5100),
        ("OK", "35", "Kingfisher", "073", 35.95m, -97.94m, 1100),
        ("OK", "35", "Canadian", "017", 35.54m, -97.98m, 1300)
    };

    private static readonly string[] Fields =
    {
        "Mesa Verde", "Cottonwood Draw", "Red Bluff", "Antelope Flat", "Sand Creek", "Juniper Ridge", "Dry Fork", "Windmill Hill"
    };

    private static readonly string[] AreaOffices = { "Permian Office", "Rockies Office", "Mid-Continent Office" };
    private static readonly string[] Superintendents = { "Marisol Whitaker", "Gideon Abernathy", "Thea Lindqvist" };

    private static readonly string[] Foremen =
    {
        "Rosa Delacroix", "Hank Oyelaran", "Priya Vandermeer", "Cal Brightwater", "June Hargrove", "Otis Nakamura"
    };

    private static readonly string[] Engineers = { "Imani Castellanos", "Wes Thornbury", "Leila Okonkwo", "Burke Halvorsen" };

    private static readonly string[] Routes =
    {
        "North Loop", "South Loop", "River Road", "Caprock East", "Caprock West", "Section 12", "County Line",
        "Highway 18", "Draw Road", "Mesa Top", "Powder River", "Cheyenne Fork", "Cimarron", "Canadian River"
    };

    private static readonly string[] WellGroups = { "Core", "Waterflood", "Non-operated candidates", "Workover queue", "Divestiture review" };

    /// <summary>The demo batteries, in the order the gauging cases are named by.</summary>
    public static IReadOnlyList<string> BatteryNames => Batteries;

    private static readonly string[] Batteries =
    {
        "Mesa Verde Central", "Cottonwood North", "Cottonwood South", "Red Bluff Battery", "Antelope Flat Battery",
        "Sand Creek East", "Sand Creek West", "Juniper Ridge Battery", "Dry Fork Battery", "Windmill Hill Battery",
        "Powder Basin Central", "Cimarron Central"
    };

    private static readonly string[] LeaseFirstWords =
    {
        "Cottonwood", "Red Bluff", "Antelope", "Sand Creek", "Juniper", "Dry Fork", "Windmill", "Coyote", "Mustang",
        "Sagebrush", "Yucca", "Prairie Dog", "Roadrunner"
    };

    private static readonly string[] LeaseSecondWords = { "State", "Federal", "Unit", "Ranch", "Fee" };

    /// <summary>Wells on each lease after the first, most to least. With the first lease's 20 they total 300.</summary>
    private static readonly int[] OtherLeaseSizes =
    {
        40, 34, 28, 20, 18, 13, 13, 9, 8, 8, 6, 6, 6, 6, 5, 5, 5, 4, 4, 4, 4, 3, 3, 3, 3, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1
    };

    private record Draft(string LeaseName, int LeaseIndex, string Number, int AreaIndex);

    public static DemoDataPlan Build(DateOnly today)
    {
        var random = new Random(Seed);

        // 1. Leases and the wells on them.
        var leaseNames = new List<string> { CaseLease };
        for (var i = 0; leaseNames.Count < OtherLeaseSizes.Length + 1; i++)
        {
            var name = LeaseFirstWords[i % LeaseFirstWords.Length] + " " +
                       LeaseSecondWords[(i / LeaseFirstWords.Length + i) % LeaseSecondWords.Length];
            if (!leaseNames.Contains(name))
            {
                leaseNames.Add(name);
            }
        }

        var drafts = new List<Draft>();
        for (var leaseIndex = 0; leaseIndex < leaseNames.Count; leaseIndex++)
        {
            var size = leaseIndex == 0 ? WellCount - OtherLeaseSizes.Sum() : OtherLeaseSizes[leaseIndex - 1];
            var areaIndex = leaseIndex % Areas.Length;
            for (var n = 1; n <= size; n++)
            {
                var number = leaseIndex == 0 && n == 2 ? "2H" : n.ToString();
                drafts.Add(new Draft(leaseNames[leaseIndex], leaseIndex, number, areaIndex));
            }
        }

        // 2. Exact quotas, shuffled, so the mix is the same on every build.
        var statuses = Shuffle(random, Quota(drafts.Count - 8, ("A", 0.70), ("PA", 0.12), ("SI", 0.08), ("TA", 0.06), ("SOLD", 0.04)));
        var classes = Shuffle(random, Quota(drafts.Count - 8, ("OIL", 0.70), ("WIW", 0.13), ("GAS", 0.11), ("WDW", 0.04), ("WSW", 0.02)));

        var wellsByLease = leaseNames.ToDictionary(x => x, _ => new List<DemoWell>());
        var sequence = 0;
        var ordinary = 0;

        foreach (var draft in drafts)
        {
            var area = Areas[draft.AreaIndex];
            sequence++;
            var isCase = draft.LeaseIndex == 0 && CaseNumbers.Contains(draft.Number);
            var api = area.StateCode + area.CountyCode + (90000 + sequence);

            var battery = Batteries[draft.LeaseIndex % Batteries.Length];
            var foreman = Foremen[draft.LeaseIndex % Foremen.Length];
            var route = Routes[draft.LeaseIndex % Routes.Length];
            var office = AreaOffices[area.State switch { "WY" => 1, "OK" => 2, _ => 0 }];
            var superintendent = Superintendents[Array.IndexOf(AreaOffices, office)];
            var engineer = Engineers[draft.LeaseIndex % Engineers.Length];
            var field = Fields[draft.LeaseIndex % Fields.Length];

            DemoAssignment Entry(DateOnly date, string status, string? classCode, string? lift, string? atBattery = null, string? note = null) =>
                new(date, status, classCode, lift, atBattery ?? battery, office, superintendent, foreman, engineer, route, note);

            var completed = new DateOnly(1985 + random.Next(0, 38), 1 + random.Next(0, 12), 1 + random.Next(0, 28));
            var totalDepth = 4000 + random.Next(0, 80) * 100;
            var hasCoordinates = random.Next(0, 2) == 0 || isCase;
            var hasReference = random.Next(0, 7) == 0;
            var group = random.Next(0, 4) == 0 ? WellGroups[random.Next(0, WellGroups.Length)] : null;
            var offsetLat = random.Next(-800, 800) / 10000m;
            var offsetLon = random.Next(-800, 800) / 10000m;
            var workingInterest = new[] { 1m, 1m, 0.75m, 0.5m, 0.875m }[random.Next(0, 5)];
            var changedOn = Between(random, completed.AddYears(1), today);
            var cycles = random.Next(0, 100) < 15;

            DemoWellbore Bore(string? name, bool horizontal, List<DemoCompletion> completions, bool coordinates = true) => new(
                name,
                hasCoordinates && coordinates ? area.Lat + offsetLat : null,
                hasCoordinates && coordinates ? area.Lon + offsetLon : null,
                area.Elevation,
                hasReference ? 14 : null,
                hasReference ? DepthReference.KellyBushing : null,
                horizontal ? totalDepth + 5000 : totalDepth,
                totalDepth - 100,
                horizontal,
                completions);

            DemoCompletion Completion(string? name, List<DemoAssignment> history) =>
                new(name, field, workingInterest, Math.Round(workingInterest * 0.8125m, 8), history.OrderBy(x => x.EffectiveDate).ToList());

            var comments = CommentPrefix;
            List<DemoWellbore> wellbores;

            if (isCase)
            {
                (comments, wellbores, api, group) = BuildCase(
                    draft.Number, api, group, today, Entry, Bore, Completion);
            }
            else
            {
                var status = statuses[ordinary];
                var classCode = classes[ordinary];
                ordinary++;
                var lift = LiftFor(random, classCode);

                var history = new List<DemoAssignment> { Entry(completed, "A", classCode, lift) };
                if (status != "A")
                {
                    history.Add(Entry(changedOn, status, classCode, status is "PA" or "SOLD" ? null : lift));
                }
                else if (cycles && changedOn.AddMonths(4) < today)
                {
                    history.Add(Entry(changedOn, "SI", classCode, lift, note: "Waiting on workover."));
                    history.Add(Entry(changedOn.AddMonths(3), "A", classCode, lift, note: "Returned to production."));
                }

                var horizontal = draft.Number.EndsWith('H') || random.Next(0, 25) == 0;
                wellbores = new List<DemoWellbore> { Bore(null, horizontal, new List<DemoCompletion> { Completion(null, history) }) };
            }

            wellsByLease[draft.LeaseName].Add(new DemoWell(
                draft.Number, api, area.State, area.County, group, comments, wellbores));
        }

        var plan = new DemoDataPlan(
            OperatorName,
            Fields.ToList(), AreaOffices.ToList(), Superintendents.ToList(), Foremen.ToList(), Engineers.ToList(),
            Routes.ToList(), WellGroups.ToList(), Batteries.ToList(),
            leaseNames.Select(x => new DemoLease(x, wellsByLease[x])).ToList());
        ChangeSomeInterests(plan, today);
        return plan;
    }

    /// <summary>How many completions have had a change of interest.</summary>
    public const int InterestChanges = 3;

    /// <summary>
    /// Gives the first few completions on the battery whose gauging is closed a smaller share from the
    /// first of the month four months back, as after a farmout. The date falls in closed days, so the
    /// demo shows what a change of interest does there. Nothing random is drawn, so the rest of the
    /// plan is what it was.
    /// </summary>
    private static void ChangeSomeInterests(DemoDataPlan plan, DateOnly today)
    {
        var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-4);
        var left = InterestChanges;
        foreach (var bore in plan.Leases.SelectMany(x => x.Wells).SelectMany(x => x.Wellbores))
        {
            for (var i = 0; i < bore.Completions.Count && left > 0; i++)
            {
                var completion = bore.Completions[i];
                var latest = completion.Assignments[^1];
                if (completion.WorkingInterest == null || latest.Battery != DemoGaugingPlanBuilder.ClosedCase || latest.StatusCode != "A"
                    || completion.Assignments[0].EffectiveDate >= from)
                {
                    continue;
                }

                var working = Math.Round(completion.WorkingInterest.Value * 0.8m, 8);
                bore.Completions[i] = completion with
                {
                    InterestChange = new DemoInterestChange(from, working, Math.Round(working * 0.8125m, 8), "Demo data: farmout of part of the working interest.")
                };
                left--;
            }
        }
    }

    // Cases that show allocation at work. They are dated back from the day of the load, so that they fall
    // inside the ninety days the demo gauging covers.

    /// <summary>The well that goes to another battery for a while and comes back.</summary>
    public const string MovedCase = "5";

    public const int MovedAwayDaysAgo = 40;
    public const int MovedBackDaysAgo = 20;

    /// <summary>The well that is shut in for a week.</summary>
    public const string ShutInCase = "7";

    public const int ShutInDaysAgo = 30;

    /// <summary>The well whose upper zone was opened a few weeks ago and waits some days for its first test.</summary>
    public const string NewZoneCase = "1";

    public const int NewZoneDaysAgo = 25;

    /// <summary>The wells on the first lease that each show one awkward case.</summary>
    public static readonly string[] CaseNumbers = { "1", "2H", "3", "4", "5", "6", "7", "8" };

    private static (string comments, List<DemoWellbore> wellbores, string? api, string? group) BuildCase(
        string number,
        string api,
        string? group,
        DateOnly today,
        Func<DateOnly, string, string?, string?, string?, string?, DemoAssignment> entry,
        Func<string?, bool, List<DemoCompletion>, bool, DemoWellbore> bore,
        Func<string?, List<DemoAssignment>, DemoCompletion> completion)
    {
        var start = new DateOnly(2012, 3, 15);
        List<DemoAssignment> Active() => new() { entry(start, "A", "OIL", "ROD", null, null) };

        switch (number)
        {
            case "1":
                return (CommentPrefix + " Two completions in one wellbore.",
                    new List<DemoWellbore>
                    {
                        bore(null, false, new List<DemoCompletion>
                        {
                            completion("Lower zone", Active()),
                            completion("Upper zone", new List<DemoAssignment> { entry(today.AddDays(-NewZoneDaysAgo), "A", "OIL", "ROD", null, "Recompleted uphole.") })
                        }, true)
                    }, api, group);

            case "2H":
            {
                var original = bore("Original hole", false, new List<DemoCompletion>
                {
                    completion("Vertical", new List<DemoAssignment>
                    {
                        entry(start, "A", "OIL", "ROD", null, null),
                        entry(new DateOnly(2021, 5, 10), "PA", "OIL", null, null, "Plugged back before the sidetrack.")
                    })
                }, true);
                var sidetrack = bore("Sidetrack 1", true, new List<DemoCompletion>
                {
                    completion("Lateral", new List<DemoAssignment> { entry(new DateOnly(2021, 9, 1), "A", "OIL", "ESP", null, null) })
                }, true);

                // The sidetrack leaves the original hole about seven tenths of the way down.
                var kickOff = Math.Round((original.TotalDepth ?? 7000) * 0.7m / 100) * 100;
                return (CommentPrefix + " Sidetracked: the original hole and a horizontal sidetrack.",
                    new List<DemoWellbore>
                    {
                        original,
                        // The lateral is plugged back just short of its own total depth, not the original hole's.
                        sidetrack with { ParentNumber = 1, KickOffPoint = kickOff, PlugBackDepth = sidetrack.TotalDepth - 100 }
                    }, api, group);
            }

            case "3":
                return (CommentPrefix + " Six status changes.",
                    new List<DemoWellbore>
                    {
                        bore(null, false, new List<DemoCompletion>
                        {
                            completion(null, new List<DemoAssignment>
                            {
                                entry(start, "A", "OIL", "FLOW", null, null),
                                entry(new DateOnly(2014, 6, 1), "A", "OIL", "ROD", null, "Put on rod pump."),
                                entry(new DateOnly(2016, 2, 12), "SI", "OIL", "ROD", null, "Low price shut-in."),
                                entry(new DateOnly(2017, 4, 3), "A", "OIL", "ROD", null, null),
                                entry(new DateOnly(2020, 4, 20), "SI", "OIL", "ROD", null, null),
                                entry(new DateOnly(2020, 11, 2), "A", "OIL", "ROD", null, null),
                                entry(new DateOnly(2024, 7, 18), "TA", "OIL", null, null, "Rods and tubing pulled.")
                            })
                        }, true)
                    }, api, group);

            case "4":
                return (CommentPrefix + " Oil well converted to water injection.",
                    new List<DemoWellbore>
                    {
                        bore(null, false, new List<DemoCompletion>
                        {
                            completion(null, new List<DemoAssignment>
                            {
                                entry(start, "A", "OIL", "ROD", null, null),
                                entry(new DateOnly(2022, 10, 1), "A", "WIW", null, null, "Converted to injection.")
                            })
                        }, true)
                    }, api, "Waterflood");

            case "5":
                return (CommentPrefix + " Moved from one battery to another.",
                    new List<DemoWellbore>
                    {
                        bore(null, false, new List<DemoCompletion>
                        {
                            completion(null, new List<DemoAssignment>
                            {
                                entry(start, "A", "OIL", "ROD", "Cottonwood North", null),
                                entry(new DateOnly(2023, 3, 16), "A", "OIL", "ROD", "Mesa Verde Central", "Flowline rerouted."),
                                entry(today.AddDays(-MovedAwayDaysAgo), "A", "OIL", "ROD", "Cottonwood North", "Back to Cottonwood North while the line is repaired."),
                                entry(today.AddDays(-MovedBackDaysAgo), "A", "OIL", "ROD", "Mesa Verde Central", "Line repaired.")
                            })
                        }, true)
                    }, api, group);

            case "6":
                return (CommentPrefix + " Plugged and abandoned.",
                    new List<DemoWellbore>
                    {
                        bore(null, false, new List<DemoCompletion>
                        {
                            completion(null, new List<DemoAssignment>
                            {
                                entry(start, "A", "OIL", "ROD", null, null),
                                entry(new DateOnly(2018, 9, 30), "PA", "OIL", null, null, null)
                            })
                        }, true)
                    }, api, group);

            case "7":
            {
                var history = Active();
                history.Add(entry(today.AddDays(-ShutInDaysAgo), "SI", "OIL", "ROD", null, "Shut in for a flowline leak."));
                history.Add(entry(today.AddDays(-ShutInDaysAgo + 7), "A", "OIL", "ROD", null, "Returned to production."));
                return (CommentPrefix + " No API number on record.",
                    new List<DemoWellbore> { bore(null, false, new List<DemoCompletion> { completion(null, history) }, true) },
                    null, group);
            }

            default:
                return (CommentPrefix + " No coordinates on record.",
                    new List<DemoWellbore> { bore(null, false, new List<DemoCompletion> { completion(null, Active()) }, false) },
                    api, group);
        }
    }

    private static string? LiftFor(Random random, string classCode)
    {
        var roll = random.Next(0, 100);
        return classCode switch
        {
            "OIL" => roll < 80 ? "ROD" : roll < 90 ? "ESP" : roll < 97 ? "FLOW" : "GL",
            "GAS" => roll < 70 ? "FLOW" : "PL",
            _ => null
        };
    }

    private static DateOnly Between(Random random, DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber;
        return days <= 0 ? to : from.AddDays(random.Next(0, days));
    }

    private static List<string> Quota(int count, params (string Code, double Share)[] shares)
    {
        var result = new List<string>();
        foreach (var (code, share) in shares.Skip(1))
        {
            result.AddRange(Enumerable.Repeat(code, (int)Math.Round(count * share)));
        }

        result.AddRange(Enumerable.Repeat(shares[0].Code, count - result.Count));
        return result;
    }

    private static List<string> Shuffle(Random random, List<string> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = random.Next(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }

        return items;
    }
}
