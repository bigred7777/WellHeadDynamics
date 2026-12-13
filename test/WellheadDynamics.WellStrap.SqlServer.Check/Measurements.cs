using System;
using System.Diagnostics;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Tenancy;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>Times a piece of work and counts the rows it read, and writes both into the result.</summary>
public static class Measurements
{
    public static async Task<T> TakeAsync<T>(CheckResult result, string what, Func<Task<T>> work)
    {
        T answer = default!;
        var clock = Stopwatch.StartNew();
        var reads = await RowsRead.Count(async () => answer = await work());
        clock.Stop();
        result.Measure(what, clock.Elapsed, reads);
        return answer;
    }
}
