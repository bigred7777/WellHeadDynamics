using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Importing;

public sealed record WorldName(Guid Id, string Name, bool IsActive = true);

public sealed record WorldLease(Guid Id, Guid OperatorId, string Name);

public sealed record WorldBattery(Guid Id, Guid OperatorId, string Name, bool IsActive);

/// <param name="ApiWellPart">The first ten digits of its API number, which is what makes two wells the same.</param>
public sealed record WorldWell(Guid LeaseId, string WellNumber, string? ApiWellPart);

/// <summary>What an organization has that a file of wells is judged against, as plain data.</summary>
public sealed class ImportWorld
{
    public List<WorldName> Operators { get; } = new();
    public List<WorldLease> Leases { get; } = new();
    public List<WorldBattery> Batteries { get; } = new();
    public List<WorldName> Statuses { get; } = new();
    public List<WorldName> Classes { get; } = new();
    public List<WorldName> LiftTypes { get; } = new();
    public List<WorldName> Fields { get; } = new();
    public List<WorldName> Routes { get; } = new();
    public List<WorldName> Foremen { get; } = new();
    public List<WorldWell> Wells { get; } = new();
}
