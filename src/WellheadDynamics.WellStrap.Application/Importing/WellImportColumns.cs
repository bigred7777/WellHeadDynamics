using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>One column the import reads.</summary>
public sealed record ImportColumn(string Heading, bool Needed, string Example)
{
    public string Key { get; } = SheetReader.Key(Heading);
}

/// <summary>The columns of the template, in its order. The template is written from this list and the check reads by it.</summary>
public static class WellImportColumns
{
    /// <summary>What the example row has for its operator. A row that still says this is the example, and is not a well.</summary>
    public const string ExampleOperator = "Example Operator (delete this row)";

    public static readonly ImportColumn Operator = new("Operator", true, ExampleOperator);
    public static readonly ImportColumn Lease = new("Lease", true, "Example Unit");
    public static readonly ImportColumn WellNumber = new("Well number", true, "5");
    public static readonly ImportColumn Status = new("Status", true, "(one from the Lists sheet)");
    public static readonly ImportColumn StatusSince = new("Status since", false, "2019-03-01");
    public static readonly ImportColumn ApiNumber = new("API number", false, "42-000-00005");
    public static readonly ImportColumn Battery = new("Battery", false, "Example Central");
    public static readonly ImportColumn Field = new("Field", false, "Example Field");
    public static readonly ImportColumn Route = new("Route", false, "North Loop");
    public static readonly ImportColumn Foreman = new("Foreman", false, "D. Ortiz");
    public static readonly ImportColumn Class = new("Class", false, "(one from the Lists sheet)");
    public static readonly ImportColumn LiftType = new("Lift type", false, "(one from the Lists sheet)");
    public static readonly ImportColumn SpudDate = new("Spud date", false, "2018-11-04");
    public static readonly ImportColumn TotalDepth = new("Total depth", false, "8450");
    public static readonly ImportColumn Latitude = new("Latitude", false, "31.9001");
    public static readonly ImportColumn Longitude = new("Longitude", false, "-102.1002");
    public static readonly ImportColumn WorkingInterest = new("Working interest", false, "87.5");
    public static readonly ImportColumn NetOilInterest = new("Net oil interest", false, "70");
    public static readonly ImportColumn NetGasInterest = new("Net gas interest", false, "70");
    public static readonly ImportColumn RegulatoryId = new("Regulatory id", false, "");
    public static readonly ImportColumn RegulatoryLeaseName = new("Regulatory lease name", false, "");
    public static readonly ImportColumn RegulatoryWellNumber = new("Regulatory well number", false, "");
    public static readonly ImportColumn Comments = new("Comments", false, "An example. Delete this row or type over it.");

    public static readonly IReadOnlyList<ImportColumn> All = new[]
    {
        Operator, Lease, WellNumber, Status, StatusSince, ApiNumber, Battery, Field, Route, Foreman, Class, LiftType, SpudDate, TotalDepth,
        Latitude, Longitude, WorkingInterest, NetOilInterest, NetGasInterest, RegulatoryId, RegulatoryLeaseName, RegulatoryWellNumber, Comments
    };

    public static readonly IReadOnlyList<ImportColumn> Needed = All.Where(x => x.Needed).ToList();
}
