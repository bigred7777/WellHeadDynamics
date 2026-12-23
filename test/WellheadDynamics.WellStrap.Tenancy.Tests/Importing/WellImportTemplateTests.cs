using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Importing;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>The workbook the site hands out to be filled in.</summary>
public class WellImportTemplateTests
{
    private static readonly Guid Producing = Guid.NewGuid();

    private static ImportWorld World() => new()
    {
        Operators = { new(Guid.NewGuid(), "Caprock Ridge Energy") },
        Statuses = { new(Producing, "Producing"), new(Guid.NewGuid(), "Shut in"), new(Guid.NewGuid(), "Drilling", false) },
        Classes = { new(Guid.NewGuid(), "Oil"), new(Guid.NewGuid(), "Gas") },
        LiftTypes = { new(Guid.NewGuid(), "Rod pump"), new(Guid.NewGuid(), "Old lift", false), new(Guid.NewGuid(), "Gas lift"), new(Guid.NewGuid(), "Flowing") }
    };

    private static XLWorkbook Open(byte[] bytes) => new(new MemoryStream(bytes));
    private static string[] Column(IXLWorksheet sheet, int column) => sheet.Column(column).CellsUsed().Select(x => x.GetString()).ToArray();

    [Fact]
    public void It_has_the_three_sheets_with_the_headings_and_an_example()
    {
        using var book = Open(WellImportTemplate.Build(World()));

        book.Worksheets.Select(x => x.Name).ShouldBe(new[] { "Wells", "Lists", "How to fill this in" });
        var wells = book.Worksheet("Wells");
        wells.Row(1).CellsUsed().Select(x => x.GetString()).ShouldBe(WellImportColumns.All.Select(x => x.Heading));
        wells.Cell(2, 1).GetString().ShouldBe(WellImportColumns.ExampleOperator);
        // The example names a status the organization really has.
        wells.Cell(2, 4).GetString().ShouldBe("Producing");
        wells.Cell(2, 11).GetString().ShouldBe("Oil");
        wells.Cell(2, 12).GetString().ShouldBe("Rod pump");
        wells.LastRowUsed()!.RowNumber().ShouldBe(2);
        wells.Row(1).Cell(1).Style.Font.Bold.ShouldBeTrue();
    }

    [Fact]
    public void Its_second_sheet_lists_what_the_organization_offers_now()
    {
        using var book = Open(WellImportTemplate.Build(World()));
        var lists = book.Worksheet("Lists");

        Column(lists, 1).ShouldBe(new[] { "Status", "Producing", "Shut in" });
        Column(lists, 2).ShouldBe(new[] { "Class", "Oil", "Gas" });
        Column(lists, 3).ShouldBe(new[] { "Lift type", "Rod pump", "Gas lift", "Flowing" });
    }

    [Fact]
    public void Its_third_sheet_says_how_in_a_few_lines()
    {
        using var book = Open(WellImportTemplate.Build(World()));
        var how = string.Join("\n", Column(book.Worksheet("How to fill this in"), 1));

        how.ShouldContain("One row is one well.");
        how.ShouldContain("Operator, Lease, Well number and Status are needed.");
        how.ShouldContain("Status, Class and Lift type must be one of those on the Lists sheet.");
        how.ShouldContain("500 rows of wells");
        how.ShouldContain("Nothing that is already here is changed.");
    }

    [Fact]
    public void Read_back_as_it_came_it_has_no_wells_and_with_a_row_typed_in_it_has_one()
    {
        var bytes = WellImportTemplate.Build(World());
        var untouched = SheetReader.Read(new MemoryStream(bytes), WellImportConsts.SheetName, WellImportConsts.MaxRows);
        Should.Throw<BusinessException>(() => WellImportChecker.Check(untouched, World(), new DateOnly(2026, 12, 23))).Code.ShouldBe("WellStrap:WellImport:NoRows");

        using var book = Open(bytes);
        var wells = book.Worksheet("Wells");
        wells.Cell(3, 1).SetValue("Caprock Ridge Energy");
        wells.Cell(3, 2).SetValue("Mesa Verde Unit");
        wells.Cell(3, 3).SetValue(7);
        wells.Cell(3, 4).SetValue("Producing");
        wells.Cell(3, 13).SetValue(new DateTime(2018, 11, 4));
        var filled = new MemoryStream();
        book.SaveAs(filled);
        filled.Position = 0;

        var outcome = WellImportChecker.Check(SheetReader.Read(filled, WellImportConsts.SheetName, WellImportConsts.MaxRows), World(), new DateOnly(2026, 12, 23));

        (outcome.Check.RowCount, outcome.Check.Good).ShouldBe((1, 1));
        outcome.Check.IgnoredHeadings.ShouldBeEmpty();
        var ready = outcome.Ready.Single();
        (ready.Row, ready.WellNumber, ready.StatusId, ready.SpudDate).ShouldBe((3, "7", Producing, new DateOnly(2018, 11, 4)));
    }

    [Fact]
    public void An_organization_with_no_class_or_lift_type_still_gets_a_template()
    {
        var bare = new ImportWorld { Statuses = { new(Producing, "Producing") } };
        using var book = Open(WellImportTemplate.Build(bare));

        book.Worksheet("Wells").Cell(2, 11).GetString().ShouldBe("");
        Column(book.Worksheet("Lists"), 2).ShouldBe(new[] { "Class" });
    }
}
