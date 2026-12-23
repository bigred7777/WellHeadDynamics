using System;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Importing;
using Xunit;
using static WellheadDynamics.WellStrap.Tenancy.Importing.Workbooks;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>A workbook read as rows of text by heading.</summary>
public class SheetReaderTests
{
    private static Sheet Read(Stream file, int max = WellImportConsts.MaxRows) => SheetReader.Read(file, "Wells", max);
    private static string Code(Action action) => Should.Throw<BusinessException>(action).Code!;

    [Theory]
    [InlineData("Well number", "wellnumber")]
    [InlineData(" WELL  number ", "wellnumber")]
    [InlineData("Well_Number", "wellnumber")]
    [InlineData("Well-number:", "wellnumber")]
    [InlineData("Lift type", "lifttype")]
    public void A_heading_is_known_whatever_its_case_spaces_or_punctuation(string heading, string key) => SheetReader.Key(heading).ShouldBe(key);

    [Fact]
    public void Rows_are_read_by_heading_whatever_the_order_of_the_columns()
    {
        var sheet = Read(One("Wells",
            Row("Well_Number", " LEASE ", "Operator", "Pumper"),
            Row("7", "Mesa Verde Unit", "Caprock", "J. Reyes"),
            Row(12, "Cottonwood Draw", " Caprock ", null)));

        sheet.Name.ShouldBe("Wells");
        sheet.Headings.ShouldBe(new[] { "Well_Number", "LEASE", "Operator", "Pumper" });
        sheet.Rows.Select(x => x.Number).ShouldBe(new[] { 2, 3 });
        sheet.Rows[0].Cells["wellnumber"].ShouldBe("7");
        sheet.Rows[0].Cells["lease"].ShouldBe("Mesa Verde Unit");
        sheet.Rows[0].Cells["pumper"].ShouldBe("J. Reyes");
        // A number typed as a number reads as it looks; outer spaces go; an empty cell is not there.
        sheet.Rows[1].Cells["wellnumber"].ShouldBe("12");
        sheet.Rows[1].Cells["operator"].ShouldBe("Caprock");
        sheet.Rows[1].Cells.ContainsKey("pumper").ShouldBeFalse();
    }

    [Fact]
    public void A_date_reads_the_same_however_it_was_typed()
    {
        var sheet = Read(One("Wells",
            Row("Well number", "Spud date", "Status since", "Comments"),
            Row("1", new DateTime(2026, 6, 15), "2026-06-15", "6/15/2026"),
            Row("2", "6/15/2026", "06/05/2026", null),
            Row("3", "the 15th", "2026-06-15 00:00:00", null)));

        (sheet.Rows[0].Cells["spuddate"], sheet.Rows[0].Cells["statussince"]).ShouldBe(("2026-06-15", "2026-06-15"));
        // Only a column of dates is read as dates.
        sheet.Rows[0].Cells["comments"].ShouldBe("6/15/2026");
        (sheet.Rows[1].Cells["spuddate"], sheet.Rows[1].Cells["statussince"]).ShouldBe(("2026-06-15", "2026-06-05"));
        // What is not a date is left for the check to say so.
        (sheet.Rows[2].Cells["spuddate"], sheet.Rows[2].Cells["statussince"]).ShouldBe(("the 15th", "2026-06-15"));
    }

    [Fact]
    public void Numbers_and_formulas_read_as_their_values()
    {
        var sheet = Read(One("Wells",
            Row("Well number", "Total depth", "Latitude", "Working interest", "API number"),
            Row("1", 8450, 31.9001, 87.5m, 4200000005d),
            Row("2", (Func<IXLCell, IXLCell>)(c => { c.FormulaA1 = "4000+450.5"; return c; }), "31.9", "100", "42-000-00007")));

        var first = sheet.Rows[0].Cells;
        (first["totaldepth"], first["latitude"], first["workinginterest"], first["apinumber"]).ShouldBe(("8450", "31.9001", "87.5", "4200000005"));
        sheet.Rows[1].Cells["totaldepth"].ShouldBe("4450.5");
        sheet.Rows[1].Cells["apinumber"].ShouldBe("42-000-00007");
    }

    [Fact]
    public void Empty_rows_are_skipped_and_the_rest_keep_their_numbers()
    {
        var sheet = Read(One("Wells",
            Row("Well number", "Lease"),
            Row("1", "A"),
            Row(null, null),
            Row("  ", null),
            Row("2", "B"),
            Row(null, null)));

        sheet.Rows.Select(x => (x.Number, x.Cells["wellnumber"])).ShouldBe(new[] { (2, "1"), (5, "2") });
    }

    [Fact]
    public void The_sheet_named_Wells_is_read_and_failing_that_the_first()
    {
        var named = Read(Many(("Notes", new[] { Row("Lease"), Row("Not this") }), ("wells", new[] { Row("Lease"), Row("This") })));
        (named.Name, named.Rows.Single().Cells["lease"]).ShouldBe(("wells", "This"));

        var first = Read(Many(("Sheet1", new[] { Row("Lease"), Row("First") }), ("Sheet2", new[] { Row("Lease"), Row("Second") })));
        (first.Name, first.Rows.Single().Cells["lease"]).ShouldBe(("Sheet1", "First"));
    }

    [Fact]
    public void A_heading_given_twice_keeps_the_first_and_a_column_with_no_heading_is_not_read()
    {
        var sheet = Read(One("Wells", Row("Lease", null, "lease", "Operator"), Row("One", "stray", "Two", "Caprock")));

        sheet.Headings.ShouldBe(new[] { "Lease", "Operator" });
        sheet.Rows.Single().Cells.Count.ShouldBe(2);
        sheet.Rows.Single().Cells["lease"].ShouldBe("One");
    }

    [Fact]
    public void What_is_not_a_workbook_is_refused_in_a_sentence()
    {
        Code(() => Read(new MemoryStream(Encoding.UTF8.GetBytes("Operator,Lease\nCaprock,Mesa")))).ShouldBe("WellStrap:WellImport:NotAWorkbook");
        Code(() => Read(new MemoryStream())).ShouldBe("WellStrap:WellImport:NotAWorkbook");
        Code(() => Read(new MemoryStream(new byte[] { 0x50, 0x4B, 0x03, 0x04, 1, 2, 3 }))).ShouldBe("WellStrap:WellImport:NotAWorkbook");
    }

    [Fact]
    public void A_sheet_with_no_rows_of_wells_is_refused()
    {
        Code(() => Read(One("Wells", Row("Operator", "Lease")))).ShouldBe("WellStrap:WellImport:NoRows");
        Code(() => Read(One("Wells"))).ShouldBe("WellStrap:WellImport:NoRows");
        Code(() => Read(One("Wells", Row("Operator"), Row(null, null), Row("  ")))).ShouldBe("WellStrap:WellImport:NoRows");
    }

    [Fact]
    public void More_rows_than_allowed_are_refused_and_exactly_that_many_are_not()
    {
        object?[][] Rows(int n) => new[] { Row("Well number") }.Concat(Enumerable.Range(1, n).Select(i => Row(i.ToString()))).ToArray();

        Read(One("Wells", Rows(5)), max: 5).Rows.Count.ShouldBe(5);
        var refused = Should.Throw<BusinessException>(() => Read(One("Wells", Rows(6)), max: 5));
        (refused.Code, refused.Data["Max"]).ShouldBe(("WellStrap:WellImport:TooManyRows", (object)5));
    }
}
