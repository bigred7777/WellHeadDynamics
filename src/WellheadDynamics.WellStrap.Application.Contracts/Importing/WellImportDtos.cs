using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Importing;

public enum ImportRowVerdict
{
    /// <summary>Would be added.</summary>
    Good = 0,

    /// <summary>Cannot be added as it is; the reasons say why.</summary>
    Wrong = 1,

    /// <summary>The well exists. It is left as it is.</summary>
    AlreadyHere = 2
}

public class ImportRowDto
{
    /// <summary>The row's number in the spreadsheet.</summary>
    public int Row { get; set; }

    /// <summary>"Mesa Verde Unit # 7", as far as the row says.</summary>
    public string Well { get; set; } = "";

    public ImportRowVerdict Verdict { get; set; }
    public List<string> Reasons { get; set; } = new();
}

/// <summary>Names of one kind that the file has and the organization does not.</summary>
public class ImportNewNamesDto
{
    /// <summary>"Operators", "Leases", "Batteries", "Fields", "Routes" or "Foremen".</summary>
    public string Kind { get; set; } = null!;

    public List<string> Names { get; set; } = new();
}

/// <summary>What the check made of a file. Nothing was written to get it.</summary>
public class WellImportCheckDto
{
    public string SheetName { get; set; } = "";
    public int RowCount { get; set; }
    public int Good { get; set; }
    public int Wrong { get; set; }
    public int AlreadyHere { get; set; }
    public List<ImportRowDto> Rows { get; set; } = new();
    public List<ImportNewNamesDto> WouldAdd { get; set; } = new();

    /// <summary>New names one letter from another of their kind, each as a sentence.</summary>
    public List<string> LookAlikes { get; set; } = new();

    /// <summary>Headings in the file that the import does not read, as they were typed.</summary>
    public List<string> IgnoredHeadings { get; set; } = new();
}

public class WellImportRecordDto
{
    public Guid Id { get; set; }

    /// <summary>"Dec 23, 2026 · 10:14 AM" by the organization's clock.</summary>
    public string AtText { get; set; } = "";

    public string Who { get; set; } = "";
    public string FileName { get; set; } = "";

    /// <summary>"238 wells · 3 operators · 12 leases".</summary>
    public string AddedText { get; set; } = "";

    public int Wells { get; set; }
    public int AlreadyHere { get; set; }
}

public class WellImportPageDto
{
    public int MaxRows { get; set; }
    public int MaxBytes { get; set; }

    /// <summary>Every load so far, newest first.</summary>
    public List<WellImportRecordDto> Loaded { get; set; } = new();
}

public class WellImportResultDto
{
    /// <summary>False when the file, checked afresh, had a row that is wrong: nothing was added.</summary>
    public bool Loaded { get; set; }

    public WellImportCheckDto Check { get; set; } = null!;
    public WellImportRecordDto? Record { get; set; }
}
