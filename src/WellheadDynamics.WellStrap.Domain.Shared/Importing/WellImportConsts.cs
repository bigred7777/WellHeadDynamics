namespace WellheadDynamics.WellStrap.Importing;

public static class WellImportConsts
{
    /// <summary>The largest file taken.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>The most rows of wells in one file.</summary>
    public const int MaxRows = 2000;

    public const int MaxFileNameLength = 260;

    /// <summary>The sheet that is read; failing one of that name, the first.</summary>
    public const string SheetName = "Wells";
}
