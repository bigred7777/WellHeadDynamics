using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shouldly;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Domain.DemoData;

public class DemoDetailPlanBuilderTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly DemoDataPlan Wells = DemoDataPlanBuilder.Build(Today);
    private static readonly DemoDetailPlan Detail = DemoDetailPlanBuilder.Build(Wells, Today);

    private static DemoWellDetail Case(string number) =>
        Detail.Wells.Single(x => x.LeaseName == "Mesa Verde Unit" && x.WellNumber == number);

    private static IEnumerable<(DemoWellDetail Well, string Owner, bool OnCompletion, DemoString String)> AllStrings() =>
        from well in Detail.Wells
        from bore in well.Wellbores
        from entry in bore.Strings.Select(s => (Owner: $"bore {bore.Number}", OnCompletion: false, String: s))
            .Concat(bore.Completions.SelectMany(c => c.Strings.Select(s => (Owner: $"bore {bore.Number} completion {c.Number}", OnCompletion: true, String: s))))
        select (well, entry.Owner, entry.OnCompletion, entry.String);

    private static DemoWell WithCompletions(DemoWell well, Func<DemoCompletion, int, DemoCompletion> change) => well with
    {
        Wellbores = well.Wellbores.Select(b => b with { Completions = b.Completions.Select(change).ToList() }).ToList()
    };

    [Fact]
    public void The_wells_plan_changes_only_by_the_sidetrack_parent_the_allocation_cases_and_three_changes_of_interest()
    {
        static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

        var sidetracks = Wells.Leases.SelectMany(l => l.Wells.SelectMany(w => w.Wellbores.Select((b, i) => (l.Name, w.WellNumber, Index: i, Bore: b))))
            .Where(x => x.Bore.ParentNumber != null || x.Bore.KickOffPoint != null).ToList();
        var only = sidetracks.ShouldHaveSingleItem();
        (only.Name, only.WellNumber, only.Index, only.Bore.ParentNumber).ShouldBe(("Mesa Verde Unit", "2H", 1, 1));
        only.Bore.KickOffPoint.ShouldBe(Math.Round(Wells.Leases[0].Wells.Single(x => x.WellNumber == "2H").Wellbores[0].TotalDepth!.Value * 0.7m / 100) * 100);

        only.Bore.PlugBackDepth.ShouldBe(only.Bore.TotalDepth - 100);

        // With the sidetrack put back as stage 1B had it and the two new members taken out, the plan is
        // the one stage 1B shipped: nothing else moved.
        var original = Wells.Leases[0].Wells.Single(x => x.WellNumber == "2H").Wellbores[0];
        var restored = Wells with
        {
            Leases = Wells.Leases.Select(l => l with
            {
                Wells = l.Wells.Select(w => w with
                {
                    Wellbores = w.Wellbores.Select(b => b.ParentNumber == null
                        ? b
                        : b with { ParentNumber = null, KickOffPoint = null, PlugBackDepth = original.PlugBackDepth }).ToList()
                }).ToList()
            }).ToList()
        };
        // Stage 4 dated three histories back from the day of the load; they too are put back as they were.
        DemoWell Earlier(DemoWell well) => well.WellNumber switch
        {
            DemoDataPlanBuilder.NewZoneCase => WithCompletions(well, (c, i) => i == 0
                ? c
                : c with { Assignments = c.Assignments.Select(a => a with { EffectiveDate = new DateOnly(2019, 8, 1) }).ToList() }),
            DemoDataPlanBuilder.MovedCase or DemoDataPlanBuilder.ShutInCase =>
                WithCompletions(well, (c, _) => c with { Assignments = c.Assignments.SkipLast(2).ToList() }),
            _ => well
        };
        restored = restored with
        {
            Leases = restored.Leases.Select((l, i) => i == 0 ? l with { Wells = l.Wells.Select(Earlier).ToList() } : l).ToList()
        };
        // Stage 20 gave three completions a change of interest; taken out, with the member it added.
        restored = restored with
        {
            Leases = restored.Leases.Select(l => l with { Wells = l.Wells.Select(w => WithCompletions(w, (c, _) => c with { InterestChange = null })).ToList() }).ToList()
        };
        var before = JsonSerializer.Serialize(restored).Replace(",\"ParentNumber\":null,\"KickOffPoint\":null", "").Replace(",\"InterestChange\":null", "");
        Hash(before).ShouldBe("3C3D2A4E3A39A557EBC9B3696A23B9256BEFAE7AD1E88E6CF930B52C2B342930");
    }

    [Fact]
    public void Two_builds_of_the_detail_are_identical()
    {
        JsonSerializer.Serialize(DemoDetailPlanBuilder.Build(Wells, Today)).ShouldBe(JsonSerializer.Serialize(Detail));
    }

    [Fact]
    public void A_wells_detail_does_not_depend_on_the_wells_around_it()
    {
        var alone = Wells with
        {
            Leases = Wells.Leases.Where(x => x.Name == "Mesa Verde Unit")
                .Select(x => x with { Wells = x.Wells.Where(w => w.WellNumber == "11").ToList() }).ToList()
        };
        JsonSerializer.Serialize(DemoDetailPlanBuilder.Build(alone, Today).Wells.Single()).ShouldBe(JsonSerializer.Serialize(Case("11")));
    }

    [Fact]
    public void About_60_percent_complete_20_partial_20_none()
    {
        var ordinary = Wells.Leases.Where(x => x.Name != "Mesa Verde Unit").Sum(x => x.Wells.Count);
        var planned = Detail.Wells.Where(x => x.LeaseName != "Mesa Verde Unit").ToList();
        var complete = planned.Count(x => x.Wellbores.Any(b => b.Completions.Count > 0));
        var partial = planned.Count - complete;

        (100.0 * complete / ordinary).ShouldBeInRange(55, 65);
        (100.0 * partial / ordinary).ShouldBeInRange(15, 25);
        (100.0 * (ordinary - planned.Count) / ordinary).ShouldBeInRange(15, 25);
        planned.Where(x => x.Wellbores.All(b => b.Completions.Count == 0))
            .All(x => x.Wellbores.All(b => b.Strings.Count > 0 && b.HoleSections.Count > 0 && b.CementJobs.Count == 0)).ShouldBeTrue();
    }

    [Fact]
    public void Every_named_detail_case_is_present()
    {
        // 9: a liner hung inside the production casing.
        var liner = Case("9").Wellbores[0].Strings.Single(x => x.TypeCode == "LINER");
        liner.TopDepth.ShouldBeGreaterThan(1000);
        liner.Components[0].TypeName.ShouldBe("Liner hanger");

        // 10: plugged, with cement on a bridge plug and a surface plug.
        var plugs = Case("10").Wellbores[0].Plugs;
        plugs.Select(x => x.TypeName).ShouldBe(new[] { "Cast iron bridge plug", "Cement plug", "Cement plug" });
        plugs[1].Bottom.ShouldBe(plugs[0].Top);
        Case("10").Wellbores[0].Completions[0].Strings.All(x => x.PulledDate != null).ShouldBeTrue();

        // 11: tubing pulled and re-run three times.
        var tubing = Case("11").Wellbores[0].Completions[0].Strings.Where(x => x.TypeCode == "TBG").OrderBy(x => x.RunDate).ToList();
        tubing.Count.ShouldBe(4);
        tubing.Count(x => x.PulledDate != null).ShouldBe(3);
        tubing[1].RunDate.ShouldBe(tubing[0].PulledDate!.Value);
        tubing[2].RunDate.ShouldBe(tubing[1].PulledDate!.Value.AddDays(2));

        // 12: closed perforations with open ones above.
        var perforations = Case("12").Wellbores[0].Completions[0].Perforations;
        var closed = perforations.Single(x => x.ClosedDate != null);
        perforations.Single(x => x.ClosedDate == null).Bottom.ShouldBeLessThan(closed.Top);

        // 13: nothing has a diameter.
        var bare = Case("13").Wellbores[0];
        bare.Strings.Concat(bare.Completions[0].Strings).SelectMany(x => x.Components).All(x => x.OutsideDiameter == null).ShouldBeTrue();

        // 2H: casing in the original hole, a liner and an ESP in the sidetrack.
        var sidetracked = Case("2H");
        sidetracked.Wellbores.Count.ShouldBe(2);
        sidetracked.Wellbores[0].Strings.Select(x => x.TypeCode).ShouldBe(new[] { "SURF", "PROD" });
        sidetracked.Wellbores[1].Strings.Single().TypeCode.ShouldBe("LINER");
        sidetracked.Wellbores[1].Completions[0].Strings.Single().Components.Select(x => x.TypeName).ShouldContain("ESP pump");
        sidetracked.Wellbores[0].Plugs.Count.ShouldBe(2);

        DemoDetailPlanBuilder.CaseNumbers.ShouldBeSubsetOf(Wells.Leases[0].Wells.Select(x => x.WellNumber));
    }

    [Fact]
    public void Every_string_respects_the_rules()
    {
        var names = DefaultListsDataSeedContributor.DefaultComponentTypes.ToDictionary(x => x.Kind, x => x.Names);
        var kinds = new Dictionary<string, StringKind>
        {
            ["SURF"] = StringKind.Casing, ["PROD"] = StringKind.Casing, ["LINER"] = StringKind.Casing,
            ["TBG"] = StringKind.Tubing, ["RODS"] = StringKind.Rods
        };

        var all = AllStrings().ToList();
        all.Count.ShouldBeGreaterThan(600);
        foreach (var (well, owner, onCompletion, s) in all)
        {
            var label = $"{well.LeaseName} {well.WellNumber} {owner} {s.TypeCode}";
            kinds.ShouldContainKey(s.TypeCode, label);
            (kinds[s.TypeCode] != StringKind.Casing).ShouldBe(onCompletion, label);
            s.RunDate.ShouldBeLessThanOrEqualTo(Today, label);
            if (s.PulledDate != null)
            {
                s.PulledDate.Value.ShouldBeGreaterThanOrEqualTo(s.RunDate, label);
                s.PulledDate.Value.ShouldBeLessThanOrEqualTo(Today, label);
            }

            s.TopDepth.ShouldBeGreaterThanOrEqualTo(0, label);
            s.Components.ShouldNotBeEmpty(label);
            foreach (var c in s.Components)
            {
                names[kinds[s.TypeCode]].ShouldContain(c.TypeName, label);
                c.Quantity.ShouldBeGreaterThan(0, label);
                c.Length.ShouldBeGreaterThan(0, label);
                (c.OutsideDiameter ?? 1).ShouldBeInRange(0.1m, 60m, label);
            }

            (s.TopDepth + s.Components.Sum(x => x.Length)).ShouldBeLessThan(60000, label);
        }

        // One string of a type per owner at a time; a pull and the next run may share a day.
        foreach (var group in all.GroupBy(x => (x.Well.LeaseName, x.Well.WellNumber, x.Owner, x.String.TypeCode)))
        {
            var ordered = group.Select(x => x.String).OrderBy(x => x.RunDate).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                ordered[i - 1].PulledDate.ShouldNotBeNull(group.Key.ToString());
                ordered[i - 1].PulledDate!.Value.ShouldBeLessThanOrEqualTo(ordered[i].RunDate, group.Key.ToString());
            }
        }
    }

    // The wells plan depends on the day it is built, and a tenant may add the detail long after it
    // loaded the wells. Whatever the day, nothing may be dated in the future or out of order.
    [Theory]
    [InlineData(2023, 1, 1)]
    [InlineData(2026, 1, 15)]
    [InlineData(2026, 6, 1)]
    [InlineData(2026, 12, 8)]
    [InlineData(2027, 3, 31)]
    [InlineData(2028, 2, 29)]
    [InlineData(2031, 7, 4)]
    public void The_dates_hold_together_whatever_day_the_data_is_built(int year, int month, int day)
    {
        var today = new DateOnly(year, month, day);
        var wells = DemoDataPlanBuilder.Build(today);
        var detail = DemoDetailPlanBuilder.Build(wells, today);

        foreach (var well in detail.Wells)
        {
            var label = $"{well.LeaseName} {well.WellNumber}";
            foreach (var bore in well.Wellbores)
            {
                var owners = new List<List<DemoString>> { bore.Strings };
                owners.AddRange(bore.Completions.Select(x => x.Strings));
                foreach (var byType in owners.SelectMany(x => x.GroupBy(s => s.TypeCode)))
                {
                    var ordered = byType.OrderBy(x => x.RunDate).ToList();
                    for (var i = 0; i < ordered.Count; i++)
                    {
                        ordered[i].RunDate.ShouldBeLessThanOrEqualTo(today, label);
                        (ordered[i].PulledDate ?? today).ShouldBeGreaterThanOrEqualTo(ordered[i].RunDate, label);
                        (ordered[i].PulledDate ?? today).ShouldBeLessThanOrEqualTo(today, label);
                        if (i > 0)
                        {
                            ordered[i - 1].PulledDate.ShouldNotBeNull(label);
                            ordered[i - 1].PulledDate!.Value.ShouldBeLessThanOrEqualTo(ordered[i].RunDate, label);
                        }
                    }
                }

                bore.CementJobs.All(x => x.JobDate <= today).ShouldBeTrue(label);
                bore.Plugs.All(x => (x.SetDate ?? today) <= today && (x.RemovedDate ?? today) >= (x.SetDate ?? today)).ShouldBeTrue(label);
                foreach (var completion in bore.Completions)
                {
                    completion.Perforations.All(x => (x.OpenedDate ?? today) <= today && (x.ClosedDate ?? today) <= today).ShouldBeTrue(label);
                    completion.Perforations.All(x => x.ClosedDate == null || x.ClosedDate >= x.OpenedDate).ShouldBeTrue(label);
                    completion.FluidLevels.All(x => x.Date <= today).ShouldBeTrue(label);
                    completion.FluidLevels.Select(x => (x.Date, x.Kind)).Distinct().Count().ShouldBe(completion.FluidLevels.Count, label);
                }
            }
        }

        // The named cases are there whatever the day.
        var cases = detail.Wells.Where(x => x.LeaseName == "Mesa Verde Unit").ToDictionary(x => x.WellNumber);
        cases["9"].Wellbores[0].Strings.ShouldContain(x => x.TypeCode == "LINER");
        cases["10"].Wellbores[0].Plugs.Count.ShouldBe(3);
        cases["10"].Wellbores[0].Completions[0].Strings.All(x => x.PulledDate != null).ShouldBeTrue();
        cases["11"].Wellbores[0].Completions[0].Strings.Count(x => x.TypeCode == "TBG").ShouldBe(4);
        cases["12"].Wellbores[0].Completions[0].Perforations.Count(x => x.ClosedDate != null).ShouldBe(1);
    }

    [Fact]
    public void Every_other_record_uses_the_default_lists_and_sensible_depths()
    {
        foreach (var bore in Detail.Wells.SelectMany(x => x.Wellbores))
        {
            bore.Plugs.All(x => DefaultListsDataSeedContributor.DefaultPlugTypes.Contains(x.TypeName)).ShouldBeTrue();
            bore.CementJobs.All(x => DefaultListsDataSeedContributor.DefaultCementTopMethods.Contains(x.TopMethod)).ShouldBeTrue();
            bore.CementJobs.All(x => x.Top < x.Bottom && x.JobDate <= Today).ShouldBeTrue();
            bore.CementJobs.Where(x => x.StringTypeCode != null).All(x => bore.Strings.Any(s => s.TypeCode == x.StringTypeCode)).ShouldBeTrue();
            bore.HoleSections.All(x => x.Top < x.Bottom).ShouldBeTrue();
            bore.Plugs.All(x => x.Top >= 0 && (x.Bottom == null || x.Bottom > x.Top)).ShouldBeTrue();
            bore.FormationTops.All(x => Detail.Formations.Contains(x.Formation) && x.Top > 0).ShouldBeTrue();
            foreach (var completion in bore.Completions)
            {
                completion.Perforations.All(x => x.Top > 0 && x.Top < x.Bottom).ShouldBeTrue();
                completion.Perforations.All(x => x.ClosedDate == null || x.ClosedDate >= x.OpenedDate).ShouldBeTrue();
                completion.FluidLevels.All(x => x.Depth > 0 && x.Date <= Today).ShouldBeTrue();
            }
        }
    }
}
