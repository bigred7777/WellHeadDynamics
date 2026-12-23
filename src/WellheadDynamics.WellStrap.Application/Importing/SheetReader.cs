using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using Volo.Abp;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>One row of a sheet: its number in the spreadsheet, and its cells by heading. An empty cell is not there.</summary>
public sealed record SheetRow(int Number, IReadOnlyDictionary<string, string> Cells)
{
    public string? this[string key] => Cells.TryGetValue(key, out var value) ? value : null;
}

/// <summary>A sheet as read: its headings as they were typed, and its rows.</summary>
public sealed record Sheet(string Name, IReadOnlyList<string> Headings, IReadOnlyList<SheetRow> Rows);

/// <summary>
/// Reads one sheet of an Excel workbook as rows of text by heading. It knows nothing of what the
/// rows mean: a number reads as it looks, a date as yyyy-MM-dd, a formula as its value.
/// </summary>
public static class SheetReader
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] DateFormats = { "yyyy-MM-dd", "M/d/yyyy", "yyyy-MM-dd HH:mm:ss", "M/d/yyyy h:mm:ss tt", "M/d/yyyy H:mm:ss" };

    /// <summary>A heading as it is known: lower case, letters and digits only.</summary>
    public static string Key(string heading) => new(heading.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>A column of dates is one whose heading ends in "date", or says since when.</summary>
    private static bool IsDate(string key) => key.EndsWith("date", StringComparison.Ordinal) || key.EndsWith("since", StringComparison.Ordinal);

    public static Sheet Read(Stream file, string sheetName, int maxRows)
    {
        XLWorkbook book;
        try
        {
            book = new XLWorkbook(file);
        }
        catch (Exception)
        {
            // Whatever the library made of it, the person is told one thing.
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NotAWorkbook);
        }

        using (book)
        {
            var sheet = book.Worksheets.FirstOrDefault(x => string.Equals(x.Name.Trim(), sheetName, StringComparison.OrdinalIgnoreCase)) ?? book.Worksheets.FirstOrDefault();
            var used = sheet?.RangeUsed();
            if (sheet == null || used == null)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NoRows);
            }

            var headings = new List<string>();
            var columns = new List<(int Column, string Key)>();
            for (var column = 1; column <= used.LastColumn().ColumnNumber(); column++)
            {
                var heading = Text(sheet.Cell(1, column), false);
                var key = heading == null ? "" : Key(heading);
                // A column with no heading is not read; of two with the same heading, the first is.
                if (key.Length > 0 && columns.All(x => x.Key != key))
                {
                    headings.Add(heading!);
                    columns.Add((column, key));
                }
            }

            var rows = new List<SheetRow>();
            for (var number = 2; number <= used.LastRow().RowNumber(); number++)
            {
                var cells = new Dictionary<string, string>();
                foreach (var (column, key) in columns)
                {
                    if (Text(sheet.Cell(number, column), IsDate(key)) is { } value)
                    {
                        cells[key] = value;
                    }
                }

                if (cells.Count == 0)
                {
                    continue;
                }

                if (rows.Count == maxRows)
                {
                    throw new BusinessException(WellStrapDomainErrorCodes.WellImport.TooManyRows).WithData("Max", maxRows);
                }

                rows.Add(new SheetRow(number, cells));
            }

            return rows.Count == 0 ? throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NoRows) : new Sheet(sheet.Name, headings, rows);
        }
    }

    /// <summary>A cell as text, trimmed; null when there is nothing in it.</summary>
    private static string? Text(IXLCell cell, bool asDate)
    {
        XLCellValue value;
        try
        {
            value = cell.Value;
        }
        catch (Exception)
        {
            // A formula that cannot be worked out here: what the file last showed for it.
            value = cell.CachedValue;
        }

        string? text;
        if (value.IsDateTime)
        {
            text = value.GetDateTime().ToString("yyyy-MM-dd", Invariant);
        }
        else if (value.IsNumber)
        {
            var number = value.GetNumber();
            text = asDate && number is > 1 and < 2958466
                ? DateTime.FromOADate(number).ToString("yyyy-MM-dd", Invariant)
                // As the spreadsheet shows it: fifteen figures, no exponent, no trail of binary rounding.
                : number.ToString("0.###############", Invariant);
        }
        else if (value.IsBoolean)
        {
            text = value.GetBoolean() ? "Yes" : "No";
        }
        else if (value.IsBlank || value.IsError)
        {
            text = null;
        }
        else
        {
            text = value.ToString(Invariant);
        }

        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return asDate && DateTime.TryParseExact(text, DateFormats, Invariant, DateTimeStyles.None, out var date) ? date.ToString("yyyy-MM-dd", Invariant) : text;
    }
}
