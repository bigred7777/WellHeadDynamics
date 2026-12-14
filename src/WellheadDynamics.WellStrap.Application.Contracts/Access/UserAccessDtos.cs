using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Access;

/// <summary>Whether a user is limited, and what is assigned to them.</summary>
public class UserAccessDto
{
    public Guid UserId { get; set; }
    public bool IsLimited { get; set; }
    public List<Guid> OperatorIds { get; set; } = new();
    public List<Guid> LeaseIds { get; set; } = new();
    public List<Guid> RouteIds { get; set; } = new();
    public List<Guid> BatteryIds { get; set; } = new();
    public List<Guid> ForemanIds { get; set; } = new();
    public List<Guid> SuperintendentIds { get; set; } = new();

    // The further kinds, added in stage 26.
    public List<Guid> AreaOfficeIds { get; set; } = new();
    public List<Guid> EngineerIds { get; set; } = new();
    public List<Guid> WellGroupIds { get; set; } = new();
    public List<Guid> StatusIds { get; set; } = new();
    public List<Guid> WellIds { get; set; } = new();

    /// <summary>
    /// The wells named, for showing. Filled when read, ignored when saved. A well the reader cannot see
    /// themselves comes with its id and no name.
    /// </summary>
    public List<AccessWellDto> Wells { get; set; } = new();
}

/// <summary>A limited user and how many of each kind are assigned to them.</summary>
public class UserAccessSummaryDto
{
    public Guid UserId { get; set; }
    public bool IsLimited { get; set; }
    public int Operators { get; set; }
    public int Leases { get; set; }
    public int Routes { get; set; }
    public int Batteries { get; set; }
    public int Foremen { get; set; }
    public int Superintendents { get; set; }
    public int AreaOffices { get; set; }
    public int Engineers { get; set; }
    public int WellGroups { get; set; }
    public int Statuses { get; set; }
    public int Wells { get; set; }
}

/// <summary>What a selection reaches today.</summary>
public class AccessPreviewDto
{
    public int Wells { get; set; }
    public int Batteries { get; set; }
}

public class AccessNameDto
{
    public AccessKind Kind { get; set; }
    public string Name { get; set; } = null!;
}

/// <summary>The current user's own limit, with names, so the screens can say what they are limited to.</summary>
public class MyAccessDto
{
    public bool IsLimited { get; set; }
    public List<AccessNameDto> Assigned { get; set; } = new();
}

/// <summary>A well as the Access dialog shows it: its number and its lease.</summary>
public class AccessWellDto
{
    public Guid Id { get; set; }
    public string? Name { get; set; }
    public string? LeaseName { get; set; }
}
