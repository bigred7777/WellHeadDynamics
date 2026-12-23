using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>How many of each thing one load of wells added.</summary>
public sealed record ImportCounts(int Wells, int Operators, int Leases, int Batteries, int Fields, int Routes, int Foremen);

/// <summary>The record of one load of wells from a file: who, when, the file's name and what it added. It holds no row of the file.</summary>
public class WellImport : CreationAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public string FileName { get; private set; } = null!;
    public DateTime AtUtc { get; private set; }
    public int Wells { get; private set; }
    public int Operators { get; private set; }
    public int Leases { get; private set; }
    public int Batteries { get; private set; }
    public int Fields { get; private set; }
    public int Routes { get; private set; }
    public int Foremen { get; private set; }

    /// <summary>Rows of the file whose well was already there, and was left as it was.</summary>
    public int AlreadyHere { get; private set; }

    protected WellImport()
    {
    }

    public WellImport(Guid id, string fileName, DateTime atUtc, ImportCounts added, int alreadyHere, Guid? tenantId) : base(id)
    {
        var name = string.IsNullOrWhiteSpace(fileName) ? "(no name)" : fileName.Trim();
        FileName = name.Length <= WellImportConsts.MaxFileNameLength ? name : name[..WellImportConsts.MaxFileNameLength];
        AtUtc = atUtc;
        (Wells, Operators, Leases, Batteries, Fields, Routes, Foremen) = added;
        AlreadyHere = alreadyHere;
        TenantId = tenantId;
    }
}
