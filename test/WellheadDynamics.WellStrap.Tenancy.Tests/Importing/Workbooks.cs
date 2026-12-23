using System;
using System.IO;
using ClosedXML.Excel;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>Workbooks made in a test, as a person would have typed them.</summary>
public static class Workbooks
{
    /// <summary>One sheet: the first row is the headings, the rest the rows. A null cell is left empty.</summary>
    public static MemoryStream One(string sheetName, params object?[][] rows) => Many((sheetName, rows));

    public static MemoryStream Many(params (string Name, object?[][] Rows)[] sheets)
    {
        using var book = new XLWorkbook();
        foreach (var (name, rows) in sheets)
        {
            var sheet = book.AddWorksheet(name);
            for (var r = 0; r < rows.Length; r++)
            {
                for (var c = 0; c < rows[r].Length; c++)
                {
                    var cell = sheet.Cell(r + 1, c + 1);
                    switch (rows[r][c])
                    {
                        case null: break;
                        case string text: cell.SetValue(text); break;
                        case DateTime date: cell.SetValue(date); break;
                        case int whole: cell.SetValue(whole); break;
                        case double number: cell.SetValue(number); break;
                        case decimal number: cell.SetValue(number); break;
                        case Func<IXLCell, IXLCell> set: set(cell); break;
                        default: throw new ArgumentException($"A cell of {rows[r][c]!.GetType().Name} is not known here.");
                    }
                }
            }
        }

        var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    public static object?[] Row(params object?[] cells) => cells;
}
