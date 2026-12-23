using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Importing;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>Files of wells made in the test and put through the real reader, check and loader.</summary>
public abstract class ImportTestBase : Access.AccessTestBase
{
    protected static readonly string[] Headings = WellImportColumns.All.Select(x => x.Heading).ToArray();

    /// <summary>A workbook on the template's headings. Each row is "Heading=value" pairs.</summary>
    protected static MemoryStream File(params string[][] rows)
    {
        var cells = rows.Select(row =>
        {
            var given = row.Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]);
            foreach (var heading in given.Keys.Where(x => !Headings.Contains(x)))
            {
                throw new ArgumentException($"{heading} is not a heading of the template.");
            }

            return Headings.Select(h => given.TryGetValue(h, out var value) ? (object?)value : null).ToArray();
        });
        return Workbooks.One("Wells", new[] { Headings.Cast<object?>().ToArray() }.Concat(cells).ToArray());
    }

    protected static string[] Row(string operatorName, string lease, string number, string status, params string[] more) =>
        new[] { $"Operator={operatorName}", $"Lease={lease}", $"Well number={number}", $"Status={status}" }.Concat(more).ToArray();

    protected async Task<WellImportOutcome> CheckAsync(Stream file)
    {
        var sheet = SheetReader.Read(file, WellImportConsts.SheetName, WellImportConsts.MaxRows);
        var world = await GetRequiredService<ImportWorldLoader>().LoadAsync();
        return WellImportChecker.Check(sheet, world, (await GetRequiredService<TenantClock>().NowAsync()).Today);
    }

    protected async Task<(WellImportOutcome Outcome, WellImport Record)> LoadAsync(Stream file, string fileName = "wells.xlsx")
    {
        var outcome = await CheckAsync(file);
        outcome.Check.Wrong.ShouldBeZero(string.Join(" ", outcome.Check.Rows.SelectMany(x => x.Reasons)));
        return (outcome, await GetRequiredService<WellImportLoader>().LoadAsync(outcome.Ready, fileName, outcome.Check.AlreadyHere));
    }
}

internal static class ImportShould
{
    public static void ShouldBeZero(this int actual, string because)
    {
        if (actual != 0)
        {
            throw new Xunit.Sdk.XunitException($"Expected no wrong rows but there were {actual}: {because}");
        }
    }
}
