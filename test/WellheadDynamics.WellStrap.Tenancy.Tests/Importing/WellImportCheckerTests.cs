using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Importing;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>A sheet of wells judged against what an organization has. No database: the world is made by hand.</summary>
public class WellImportCheckerTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);
    private static readonly Guid Caprock = Guid.NewGuid(), Juniper = Guid.NewGuid(), MesaVerde = Guid.NewGuid(), Central = Guid.NewGuid();
    private static readonly Guid Producing = Guid.NewGuid(), ShutIn = Guid.NewGuid(), Oil = Guid.NewGuid(), RodPump = Guid.NewGuid(), NorthLoop = Guid.NewGuid();

    private static ImportWorld World() => new()
    {
        Operators = { new(Caprock, "Caprock Ridge Energy"), new(Juniper, "Juniper Partners") },
        Leases = { new(MesaVerde, Caprock, "Mesa Verde Unit") },
        Batteries = { new(Central, Caprock, "Mesa Verde Central", true), new(Guid.NewGuid(), Caprock, "Old Battery", false) },
        Statuses = { new(Producing, "Producing"), new(ShutIn, "Shut in"), new(Guid.NewGuid(), "Drilling", false) },
        Classes = { new(Oil, "Oil") },
        LiftTypes = { new(RodPump, "Rod pump") },
        Fields = { new(Guid.NewGuid(), "Mesa Verde") },
        Routes = { new(NorthLoop, "North Loop"), new(Guid.NewGuid(), "Old Loop", false) },
        Foremen = { new(Guid.NewGuid(), "D. Ortiz") },
        Wells = { new(MesaVerde, "5", "4200000005") }
    };

    /// <summary>A sheet from rows of "Heading=value" pairs; a full good row unless told otherwise.</summary>
    private static Sheet SheetOf(params string[][] rows)
    {
        var parsed = rows.Select(row => row.Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1])).ToList();
        var headings = parsed.SelectMany(x => x.Keys).Distinct().ToList();
        return new Sheet("Wells", headings, parsed.Select((cells, i) => new SheetRow(i + 2,
            cells.Where(x => x.Value.Length > 0).ToDictionary(x => SheetReader.Key(x.Key), x => x.Value))).ToList());
    }

    private static string[] Good(string number = "7", params string[] more)
    {
        var cells = new Dictionary<string, string> { ["Operator"] = "Caprock Ridge Energy", ["Lease"] = "Mesa Verde Unit", ["Well number"] = number, ["Status"] = "Producing" };
        foreach (var pair in more.Select(x => x.Split('=', 2)))
        {
            cells[pair[0]] = pair[1];
        }

        return cells.Select(x => $"{x.Key}={x.Value}").ToArray();
    }

    private static WellImportOutcome Check(params string[][] rows) => WellImportChecker.Check(SheetOf(rows), World(), Today);
    private static ImportRowDto Only(params string[] more) => Check(Good("7", more)).Check.Rows.Single();

    private static void WrongFor(string cell, string reason)
    {
        var row = Only(cell);
        row.Verdict.ShouldBe(ImportRowVerdict.Wrong);
        row.Reasons.ShouldBe(new[] { reason });
    }

    [Fact]
    public void A_full_row_is_good_and_ready_with_what_it_names()
    {
        var outcome = Check(Good("7",
            "Status since=2019-03-01", "API number=42-000-00007", "Battery=mesa verde central", "Field=Mesa Verde", "Route= North Loop", "Foreman=D. Ortiz",
            "Class=oil", "Lift type=ROD PUMP", "Spud date=2018-11-04", "Total depth=8450", "Latitude=31.9001", "Longitude=-102.1002",
            "Working interest=87.5", "Net oil interest=70", "Net gas interest=0", "Regulatory id=R-7", "Regulatory lease name=MESA VERDE", "Regulatory well number=7A", "Comments=From the old list"));

        var row = outcome.Check.Rows.Single();
        (row.Row, row.Well, row.Verdict).ShouldBe((2, "Mesa Verde Unit # 7", ImportRowVerdict.Good));
        row.Reasons.ShouldBeEmpty();
        (outcome.Check.RowCount, outcome.Check.Good, outcome.Check.Wrong, outcome.Check.AlreadyHere).ShouldBe((1, 1, 0, 0));
        outcome.Check.WouldAdd.ShouldBeEmpty();

        var ready = outcome.Ready.Single();
        (ready.Row, ready.Operator, ready.Lease, ready.WellNumber, ready.ApiNumber).ShouldBe((2, new NameRef(Caprock, "Caprock Ridge Energy"), new NameRef(MesaVerde, "Mesa Verde Unit"), "7", "4200000007"));
        (ready.StatusId, ready.StatusSince, ready.ClassId, ready.LiftTypeId).ShouldBe((Producing, new DateOnly(2019, 3, 1), Oil, RodPump));
        // The spelling already here wins.
        (ready.Battery, ready.Route).ShouldBe((new NameRef(Central, "Mesa Verde Central"), new NameRef(NorthLoop, "North Loop")));
        (ready.SpudDate, ready.TotalDepth, ready.Latitude, ready.Longitude).ShouldBe((new DateOnly(2018, 11, 4), 8450m, 31.9001m, -102.1002m));
        // Percent in the file, a fraction in the product.
        (ready.WorkingInterest, ready.NetOilInterest, ready.NetGasInterest).ShouldBe((0.875m, 0.7m, 0m));
        (ready.RegulatoryId, ready.RegulatoryLeaseName, ready.RegulatoryWellNumber, ready.Comments).ShouldBe(("R-7", "MESA VERDE", "7A", "From the old list"));
    }

    [Fact]
    public void A_row_with_only_what_is_needed_is_good_and_its_status_begins_today()
    {
        var ready = Check(Good()).Ready.Single();

        ready.StatusSince.ShouldBe(Today);
        (ready.ApiNumber, ready.Battery, ready.Field, ready.Route, ready.Foreman, ready.ClassId, ready.LiftTypeId, ready.TotalDepth, ready.WorkingInterest, ready.Comments)
            .ShouldBe((null, null, null, null, null, null, null, null, null, null));
    }

    [Fact]
    public void Every_reason_a_row_is_wrong_is_given_not_only_the_first()
    {
        var row = Check(new[] { "Operator=", "Lease=Mesa Verde Unit", "Well number=", "Status=Producing oil", "Total depth=deep" }).Check.Rows.Single();

        row.Verdict.ShouldBe(ImportRowVerdict.Wrong);
        row.Well.ShouldBe("Mesa Verde Unit");
        row.Reasons.ShouldBe(new[]
        {
            "Operator is missing.", "Well number is missing.",
            "Status \"Producing oil\" is not one of the statuses set up here. See the Lists sheet of the template.",
            "Total depth \"deep\" is not a number."
        });
    }

    [Theory]
    [InlineData("Lease=", "Lease is missing.")]
    [InlineData("Status=", "Status is missing.")]
    [InlineData("Status=Drilling", "Status \"Drilling\" is no longer offered here. Offer it again under Setup, Lists, or use another.")]
    [InlineData("Class=Crude", "Class \"Crude\" is not one of the classes set up here. See the Lists sheet of the template.")]
    [InlineData("Lift type=Beam", "Lift type \"Beam\" is not one of the lift types set up here. See the Lists sheet of the template.")]
    [InlineData("Battery=old battery", "Battery \"Old Battery\" is here but no longer in use. Put it back in use under Setup, or name another.")]
    [InlineData("Route=Old Loop", "Route \"Old Loop\" is here but no longer in use. Put it back in use under Setup, or name another.")]
    [InlineData("Status since=last spring", "Status since \"last spring\" is not a date. Write it as 2026-06-15.")]
    [InlineData("Status since=2026-12-24", "Status since 2026-12-24 is after today. A status cannot begin in the future.")]
    [InlineData("Spud date=13/45/2020", "Spud date \"13/45/2020\" is not a date. Write it as 2026-06-15.")]
    [InlineData("Total depth=-1", "Total depth -1 must be from 0 to 60000.")]
    [InlineData("Total depth=60001", "Total depth 60001 must be from 0 to 60000.")]
    [InlineData("Working interest=125", "Working interest 125 must be from 0 to 100.")]
    [InlineData("Net oil interest=-0.5", "Net oil interest -0.5 must be from 0 to 100.")]
    [InlineData("Net gas interest=x", "Net gas interest \"x\" is not a number.")]
    [InlineData("API number=42-000", "API number \"42-000\" must have 10, 12 or 14 digits.")]
    [InlineData("Well number=12345678901234567", "Well number is longer than 16 characters.")]
    [InlineData("Regulatory id=123456789012345678901234567890123", "Regulatory id is longer than 32 characters.")]
    public void Each_thing_wrong_with_a_cell_has_its_own_sentence(string cell, string reason) => WrongFor(cell, reason);

    [Fact]
    public void A_position_needs_both_parts_each_in_range()
    {
        WrongFor("Latitude=31.9", "Latitude and Longitude go together: give both or neither.");
        Check(Good("7", "Latitude=91", "Longitude=-181")).Check.Rows.Single().Reasons
            .ShouldBe(new[] { "Latitude 91 must be from -90 to 90.", "Longitude -181 must be from -180 to 180." });
        Only("Latitude=-90", "Longitude=180").Verdict.ShouldBe(ImportRowVerdict.Good);
    }

    [Fact]
    public void Names_longer_than_the_product_keeps_are_wrong()
    {
        var name = new string('x', 65);
        foreach (var heading in new[] { "Battery", "Field", "Route", "Foreman", "Regulatory lease name", "Regulatory well number" })
        {
            WrongFor($"{heading}={name}", $"{heading} is longer than 64 characters.");
        }

        Check(new[] { $"Operator={name}", $"Lease={name}", "Well number=1", "Status=Producing" }).Check.Rows.Single().Reasons
            .ShouldBe(new[] { "Operator is longer than 64 characters.", "Lease is longer than 64 characters." });
        WrongFor($"Comments={new string('x', 2001)}", "Comments is longer than 2000 characters.");
    }

    /// <summary>The limits above are the well page's own. If one moves there, this says so.</summary>
    [Fact]
    public void The_limits_are_the_ones_the_wells_own_page_keeps()
    {
        static T Of<T>(Type dto, string property) where T : Attribute => dto.GetProperty(property)!.GetCustomAttribute<T>()!;

        var depth = Of<RangeAttribute>(typeof(SaveWellboreDto), nameof(SaveWellboreDto.TotalDepth));
        (Convert.ToDecimal(depth.Minimum), Convert.ToDecimal(depth.Maximum)).ShouldBe((WellImportChecker.MinDepth, WellImportChecker.MaxDepth));
        foreach (var interest in new[] { nameof(SaveInterestDto.WorkingInterest), nameof(SaveInterestDto.NetOilInterest), nameof(SaveInterestDto.NetGasInterest) })
        {
            var range = Of<RangeAttribute>(typeof(SaveInterestDto), interest);
            (Convert.ToDecimal(range.Minimum), Convert.ToDecimal(range.Maximum)).ShouldBe((0m, 1m));
        }

        Of<StringLengthAttribute>(typeof(CompletionFieldsDto), nameof(CompletionFieldsDto.RegulatoryId)).MaximumLength.ShouldBe(WellConsts.MaxRegulatoryIdLength);
        Of<StringLengthAttribute>(typeof(CompletionFieldsDto), nameof(CompletionFieldsDto.RegulatoryLeaseName)).MaximumLength.ShouldBe(WellConsts.MaxNameLength);
        Of<StringLengthAttribute>(typeof(CompletionFieldsDto), nameof(CompletionFieldsDto.RegulatoryWellNumber)).MaximumLength.ShouldBe(WellConsts.MaxOfficialWellNumberLength);
    }

    [Fact]
    public void A_well_that_is_already_here_is_left_alone_whatever_else_its_row_says()
    {
        var check = Check(
            Good("9", "API number=42-000-00005-00-00"),
            Good("5"),
            new[] { "Operator=CAPROCK RIDGE ENERGY", "Lease=mesa verde unit", "Well number=5", "Status=Nonsense", "Total depth=deep" }).Check;

        check.Rows.Select(x => x.Verdict).ShouldAllBe(x => x == ImportRowVerdict.AlreadyHere);
        check.Rows[0].Reasons.ShouldBe(new[] { "Same API number as a well already here. It will be left as it is." });
        check.Rows[1].Reasons.ShouldBe(new[] { "A well of this lease and number is already here. It will be left as it is." });
        check.Rows[2].Reasons.ShouldBe(new[] { "A well of this lease and number is already here. It will be left as it is." });
        (check.Good, check.Wrong, check.AlreadyHere).ShouldBe((0, 0, 3));
    }

    [Fact]
    public void The_same_well_twice_in_the_file_makes_the_later_row_wrong()
    {
        var check = Check(
            Good("7", "API number=4200000007"),
            Good("8"),
            Good("7"),
            new[] { "Operator=Caprock Ridge Energy", "Lease=Other Lease", "Well number=1", "Status=Producing", "API number=42-000-00007-01" },
            new[] { "Operator=Juniper Partners", "Lease=Mesa Verde Unit", "Well number=7", "Status=Producing" },
            Good("8 ")).Check;

        check.Rows.Select(x => x.Verdict).ShouldBe(new[]
        {
            ImportRowVerdict.Good, ImportRowVerdict.Good, ImportRowVerdict.Wrong, ImportRowVerdict.Wrong, ImportRowVerdict.Good, ImportRowVerdict.Wrong
        });
        check.Rows[2].Reasons.ShouldBe(new[] { "The same well is on row 2." });
        // The same API number under another lease is the same well.
        check.Rows[3].Reasons.ShouldBe(new[] { "The same well is on row 2." });
        check.Rows[5].Reasons.ShouldBe(new[] { "The same well is on row 3." });
    }

    [Fact]
    public void Names_that_are_not_here_yet_are_listed_once_each_from_good_rows_only()
    {
        var check = Check(
            new[] { "Operator=Red Mesa Oil", "Lease=Flats", "Well number=1", "Status=Producing", "Battery=Flats Battery", "Field=Flats", "Route=River", "Foreman=M. Tanaka" },
            new[] { "Operator= red mesa oil ", "Lease=FLATS", "Well number=2", "Status=Producing", "Battery=flats battery", "Field=flats", "Route=river", "Foreman=m. tanaka" },
            new[] { "Operator=Juniper Partners", "Lease=Flats", "Well number=1", "Status=Producing", "Route=North Loop" },
            new[] { "Operator=Never Added", "Lease=Nor This", "Well number=1", "Status=Nonsense", "Route=Nor That" },
            Good("5", "Route=Not From An Already Here Row")).Check;

        check.WouldAdd.Select(x => (x.Kind, string.Join("|", x.Names))).ShouldBe(new[]
        {
            ("Operators", "Red Mesa Oil"), ("Leases", "Flats (Red Mesa Oil)|Flats (Juniper Partners)"), ("Batteries", "Flats Battery"),
            ("Fields", "Flats"), ("Routes", "River"), ("Foremen", "M. Tanaka")
        });
    }

    [Fact]
    public void A_new_lease_is_named_plainly_unless_two_operators_have_one_of_that_name()
    {
        Check(new[] { "Operator=Juniper Partners", "Lease=Flats", "Well number=1", "Status=Producing" }).Check.WouldAdd
            .Single().Names.ShouldBe(new[] { "Flats" });
    }

    [Fact]
    public void Rows_that_name_the_same_new_thing_are_ready_with_one_spelling()
    {
        var ready = Check(
            new[] { "Operator=Red Mesa Oil", "Lease=Flats", "Well number=1", "Status=Producing", "Battery=Flats Battery" },
            new[] { "Operator=RED MESA OIL", "Lease=flats", "Well number=2", "Status=Producing", "Battery=FLATS BATTERY" }).Ready;

        ready.Select(x => (x.Operator, x.Lease, x.Battery)).Distinct().Single()
            .ShouldBe((new NameRef(null, "Red Mesa Oil"), new NameRef(null, "Flats"), new NameRef(null, "Flats Battery")));
    }

    [Fact]
    public void A_battery_is_known_by_its_name_alone_whoever_operates_it()
    {
        // Battery names are one to an organization, so another operator's well may name it.
        var outcome = Check(new[] { "Operator=Juniper Partners", "Lease=Flats", "Well number=1", "Status=Producing", "Battery=Mesa Verde Central" });

        outcome.Ready.Single().Battery.ShouldBe(new NameRef(Central, "Mesa Verde Central"));
        outcome.Check.WouldAdd.Select(x => x.Kind).ShouldBe(new[] { "Leases" });
    }

    [Fact]
    public void A_new_name_one_letter_from_another_is_pointed_out()
    {
        var check = Check(
            new[] { "Operator=Juniper Partner", "Lease=Mesa Verde Unit", "Well number=1", "Status=Producing", "Route=North Lop", "Field=Mesa Verda", "Foreman=Al" },
            new[] { "Operator=Caprock Ridge Energy", "Lease=Mesa Verde Units", "Well number=2", "Status=Producing", "Battery=Flats Battery", "Foreman=Alf" },
            new[] { "Operator=Caprock Ridge Energy", "Lease=Cottonwood", "Well number=3", "Status=Producing", "Battery=Flat Battery", "Foreman=Ale" }).Check;

        check.Wrong.ShouldBe(0);
        check.LookAlikes.ShouldBe(new[]
        {
            "\"Juniper Partner\" is one letter from \"Juniper Partners\". If they are the same operator, correct the file.",
            "\"Mesa Verde Units\" is one letter from \"Mesa Verde Unit\". If they are the same lease, correct the file.",
            "\"Flat Battery\" is one letter from \"Flats Battery\". If they are the same battery, correct the file.",
            "\"Mesa Verda\" is one letter from \"Mesa Verde\". If they are the same field, correct the file.",
            "\"North Lop\" is one letter from \"North Loop\". If they are the same route, correct the file.",
            "\"Ale\" is one letter from \"Alf\". If they are the same foreman, correct the file."
        });
    }

    [Fact]
    public void Leases_of_different_operators_are_not_look_alikes_and_names_far_apart_are_not()
    {
        Check(
            new[] { "Operator=Juniper Partners", "Lease=Mesa Verde Units", "Well number=1", "Status=Producing", "Route=South Loop", "Foreman=D. Ortega" }).Check.LookAlikes.ShouldBeEmpty();
    }

    [Fact]
    public void The_templates_example_row_is_not_a_row()
    {
        var example = WellImportColumns.All.Select(x => $"{x.Heading}={x.Example}").ToArray();
        var check = Check(example, Good()).Check;

        (check.RowCount, check.Good).ShouldBe((1, 1));
        check.Rows.Single().Row.ShouldBe(3);
        check.WouldAdd.ShouldBeEmpty();

        // With only the example left in it, the file has no wells.
        Should.Throw<BusinessException>(() => Check(example)).Code.ShouldBe("WellStrap:WellImport:NoRows");
    }

    [Fact]
    public void Headings_it_does_not_read_are_named_and_a_needed_one_missing_stops_it()
    {
        var check = Check(Good("7", "Pumper=J. Reyes", "County=Somewhere")).Check;
        check.IgnoredHeadings.ShouldBe(new[] { "Pumper", "County" });
        check.SheetName.ShouldBe("Wells");

        var missing = Should.Throw<BusinessException>(() => Check(new[] { "Operator=Caprock Ridge Energy", "Lease=Mesa Verde Unit", "Well number=7" }));
        (missing.Code, missing.Data["Column"]).ShouldBe(("WellStrap:WellImport:MissingColumn", (object)"Status"));
    }

    [Fact]
    public void The_counts_add_up()
    {
        var check = Check(Good("5"), Good("7"), Good("8", "Status=Nonsense"), Good("9"), Good("9")).Check;

        (check.RowCount, check.Good, check.Wrong, check.AlreadyHere).ShouldBe((5, 2, 2, 1));
        check.Rows.Count.ShouldBe(5);
    }
}
