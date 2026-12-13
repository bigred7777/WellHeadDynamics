using System;
using System.Collections.Generic;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Tenants;

/// <summary>
/// Whether each tenant's profile says it is switched on, kept for the length of one unit of work,
/// which is one request. A request asks once for every kind of record it touches; the row is read
/// the first time. Nothing is kept from one request to the next, so a tenant that is switched off
/// is refused from its next request, and where there is no unit of work nothing is kept at all.
/// </summary>
public static class TenantActiveMemo
{
    private const string Key = "WellStrap.Tenants.TenantActiveMemo";

    /// <summary>What this unit of work found for the tenant, or null when it has not looked.</summary>
    public static bool? Get(IUnitOfWork? unitOfWork, Guid tenantId) =>
        unitOfWork != null && unitOfWork.Items.TryGetValue(Key, out var found) && found is Dictionary<Guid, bool> kept
            && kept.TryGetValue(tenantId, out var active)
            ? active
            : null;

    public static void Set(IUnitOfWork? unitOfWork, Guid tenantId, bool active)
    {
        if (unitOfWork == null)
        {
            return;
        }

        if (!unitOfWork.Items.TryGetValue(Key, out var found) || found is not Dictionary<Guid, bool> kept)
        {
            kept = new Dictionary<Guid, bool>();
            unitOfWork.Items[Key] = kept;
        }

        kept[tenantId] = active;
    }

    /// <summary>Drops what is kept for the tenant, because its profile is being written.</summary>
    public static void Forget(IUnitOfWork? unitOfWork, Guid tenantId)
    {
        if (unitOfWork != null && unitOfWork.Items.TryGetValue(Key, out var found) && found is Dictionary<Guid, bool> kept)
        {
            kept.Remove(tenantId);
        }
    }
}
