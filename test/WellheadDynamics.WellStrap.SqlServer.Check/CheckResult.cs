using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// What a run of the check found, step by step, with its measurements. It is written as a short text
/// file meant to be read by a person and pasted into a message, so it never holds the connection
/// string or anything from it but the scratch database's name.
/// </summary>
public class CheckResult
{
    public const string FileName = "sql-server-check-result.txt";

    private readonly string? _connectionString;
    private readonly List<(string State, string Step, string? Detail)> _steps = new();
    private readonly List<(string What, TimeSpan Time, long Reads)> _measurements = new();
    private readonly List<(string Name, long Seeks, long Scans)> _indexes = new();

    public CheckResult(string? connectionString)
    {
        _connectionString = connectionString;
    }

    public bool AllPassed => _steps.Count > 0 && _steps.All(x => x.State == "passed");

    public bool AnyFailed => _steps.Any(x => x.State == "FAILED");

    public void Passed(string step, string? detail = null) => _steps.Add(("passed", step, detail));

    public void Failed(string step, Exception why) =>
        _steps.Add(("FAILED", step, $"{why.GetType().Name}: {why.Message}".ReplaceLineEndings(" ")));

    public void NotRun(string step) => _steps.Add(("not run", step, null));

    public void Measure(string what, TimeSpan time, long reads) => _measurements.Add((what, time, reads));

    public void Index(string name, long seeks, long scans) => _indexes.Add((name, seeks, scans));

    public IReadOnlyList<(string What, TimeSpan Time, long Reads)> Measurements => _measurements;

    public string Text(CheckSettings settings, string? serverVersion, DateTime when)
    {
        var text = new StringBuilder();
        text.AppendLine("WellStrap SQL Server check");
        text.AppendLine($"Run: {when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
        text.AppendLine($"Database: {settings.DatabaseName}");
        text.AppendLine($"Server version: {serverVersion?.ReplaceLineEndings(" ").Trim() ?? "not read"}");
        text.AppendLine($"Wells: {settings.Wells.ToString("N0", CultureInfo.InvariantCulture)}");
        if (settings.SizeNote != null)
        {
            text.AppendLine(settings.SizeNote);
        }

        text.AppendLine();
        text.AppendLine($"Result: {(AllPassed ? "passed" : AnyFailed ? "FAILED" : "nothing was run")}");
        text.AppendLine();
        text.AppendLine("Steps");
        foreach (var (state, step, detail) in _steps)
        {
            text.AppendLine($"  {$"[{state}]",-9} {step}{(detail == null ? "" : $": {detail}")}");
        }

        if (_measurements.Count > 0)
        {
            var width = _measurements.Max(x => x.What.Length);
            text.AppendLine();
            text.AppendLine("Measurements");
            text.AppendLine($"  {"What".PadRight(width)}  {"Seconds",9}  {"Rows read",10}");
            foreach (var (what, time, reads) in _measurements)
            {
                text.AppendLine(
                    $"  {what.PadRight(width)}  {time.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture),9}  {reads.ToString("N0", CultureInfo.InvariantCulture),10}");
            }
        }

        if (_indexes.Count > 0)
        {
            var width = _indexes.Max(x => x.Name.Length);
            text.AppendLine();
            text.AppendLine("Indexes on the completion history, while the scope ran");
            text.AppendLine($"  {"Index".PadRight(width)}  {"Searches",9}  {"Scans",7}");
            foreach (var (name, seeks, scans) in _indexes)
            {
                text.AppendLine($"  {name.PadRight(width)}  {seeks,9}  {scans,7}");
            }
        }

        return CheckSettings.Hide(text.ToString(), _connectionString).ReplaceLineEndings("\n");
    }

    /// <summary>Writes the result into the directory and returns the file's path.</summary>
    public string Write(string directory, CheckSettings settings, string? serverVersion, DateTime when)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FileName);
        File.WriteAllText(path, Text(settings, serverVersion, when));
        return path;
    }
}
