using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>
/// The workbook an organization fills in: the headings and an example, the statuses, classes and
/// lift types it offers now, and a few lines on how. Written from the same list of columns the
/// check reads by, so the two cannot drift apart.
/// </summary>
public static class WellImportTemplate
{
    public const string FileName = "wellstrap-wells-template.xlsx";
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static readonly IReadOnlyList<string> How = new[]
    {
        "One row is one well. It is added with its first completion.",
        "Operator, Lease, Well number and Status are needed. Every other column may be left empty.",
        "Status, Class and Lift type must be one of those on the Lists sheet.",
        "An operator, lease, battery, field, route or foreman that is not here yet is added with the wells. The check lists them first, so look for misspellings.",
        "Dates are written as 2026-06-15. Status since is the day of the import when left empty, and cannot be after today.",
        "An API number has 10, 12 or 14 digits, with or without dashes.",
        "Working interest and the two net interests are percent, from 0 to 100.",
        "Latitude and Longitude go together.",
        "Columns are found by their headings and may be in any order. A column the import does not read is ignored.",
        "Row 2 is an example. Delete it or type over it; while its operator still says it is an example it is not loaded.",
        "A well that is already here (the same API number, or the same lease and well number) is left as it is. Nothing that is already here is changed.",
        $"A file may be up to 5 MB and {WellImportConsts.MaxRows:N0} rows of wells. Split a longer list into files and load each."
    };

    public static byte[] Build(ImportWorld world)
    {
        static List<string> Offered(IEnumerable<WorldName> list) => list.Where(x => x.IsActive).Select(x => x.Name).ToList();
        var statuses = Offered(world.Statuses);
        var classes = Offered(world.Classes);
        var liftTypes = Offered(world.LiftTypes);

        using var book = new XLWorkbook();
        var wells = book.AddWorksheet(WellImportConsts.SheetName);
        for (var i = 0; i < WellImportColumns.All.Count; i++)
        {
            var column = WellImportColumns.All[i];
            wells.Cell(1, i + 1).SetValue(column.Heading);
            // The example names what the organization really offers, so that it would pass the check.
            var example = column == WellImportColumns.Status ? statuses.FirstOrDefault()
                : column == WellImportColumns.Class ? classes.FirstOrDefault()
                : column == WellImportColumns.LiftType ? liftTypes.FirstOrDefault()
                : column.Example;
            if (!string.IsNullOrEmpty(example))
            {
                wells.Cell(2, i + 1).SetValue(example);
            }
        }

        var headings = wells.Range(1, 1, 1, WellImportColumns.All.Count);
        headings.Style.Font.Bold = true;
        headings.Style.Fill.BackgroundColor = XLColor.FromHtml("#E0E7FF");
        wells.Row(2).Style.Font.Italic = true;
        wells.Row(2).Style.Font.FontColor = XLColor.FromHtml("#71717A");
        // Everything is text to this sheet: a well number of 007 or an API number keeps its zeros.
        wells.Columns(1, WellImportColumns.All.Count).Style.NumberFormat.Format = "@";
        wells.SheetView.FreezeRows(1);
        wells.Columns().AdjustToContents();

        var lists = book.AddWorksheet("Lists");
        void List(int column, string heading, List<string> names)
        {
            lists.Cell(1, column).SetValue(heading);
            lists.Cell(1, column).Style.Font.Bold = true;
            for (var i = 0; i < names.Count; i++)
            {
                lists.Cell(i + 2, column).SetValue(names[i]);
            }
        }

        List(1, WellImportColumns.Status.Heading, statuses);
        List(2, WellImportColumns.Class.Heading, classes);
        List(3, WellImportColumns.LiftType.Heading, liftTypes);
        lists.Columns().AdjustToContents();

        var how = book.AddWorksheet("How to fill this in");
        for (var i = 0; i < How.Count; i++)
        {
            how.Cell(i + 1, 1).SetValue(How[i]);
        }

        how.Column(1).Width = 120;

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }
}
