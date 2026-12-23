namespace WellheadDynamics.WellStrap.Importing;

public static class WellImportConsts
{
    /// <summary>The largest file taken.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>
    /// The most rows of wells in one file. A load is one request and adds each well as the Add well
    /// page would, at some hundredths of a second a well; this keeps it well inside what a host
    /// allows a request. A longer list is split into files.
    /// </summary>
    public const int MaxRows = 500;

    public const int MaxFileNameLength = 260;

    /// <summary>The sheet that is read; failing one of that name, the first.</summary>
    public const string SheetName = "Wells";
}
