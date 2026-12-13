using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Tenants;

/// <summary>
/// Wraps ABP's tenant store. It decrypts stored connection strings and sets
/// each tenant's active flag from its <see cref="TenantProfile"/>.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ITenantStore))]
public class WellStrapTenantStore : ITenantStore, ITransientDependency
{
    private readonly TenantStore _inner;
    private readonly ITenantProfileRepository _profiles;
    private readonly ConnectionStringProtector _protector;
    private readonly IUnitOfWorkManager _unitsOfWork;

    public WellStrapTenantStore(
        TenantStore inner,
        ITenantProfileRepository profiles,
        ConnectionStringProtector protector,
        IUnitOfWorkManager unitsOfWork)
    {
        _inner = inner;
        _profiles = profiles;
        _protector = protector;
        _unitsOfWork = unitsOfWork;
    }

    public async Task<TenantConfiguration?> FindAsync(string normalizedName)
    {
        return await ApplyAsync(await _inner.FindAsync(normalizedName));
    }

    public async Task<TenantConfiguration?> FindAsync(Guid id)
    {
        return await ApplyAsync(await _inner.FindAsync(id));
    }

    public async Task<IReadOnlyList<TenantConfiguration>> GetListAsync(bool includeDetails = false)
    {
        var result = new List<TenantConfiguration>();
        foreach (var configuration in await _inner.GetListAsync(includeDetails))
        {
            result.Add((await ApplyAsync(configuration))!);
        }

        return result;
    }

    [Obsolete("Use FindAsync method.")]
    public TenantConfiguration? Find(string normalizedName)
    {
        return Volo.Abp.Threading.AsyncHelper.RunSync(() => FindAsync(normalizedName));
    }

    [Obsolete("Use FindAsync method.")]
    public TenantConfiguration? Find(Guid id)
    {
        return Volo.Abp.Threading.AsyncHelper.RunSync(() => FindAsync(id));
    }

    private async Task<TenantConfiguration?> ApplyAsync(TenantConfiguration? source)
    {
        if (source == null)
        {
            return null;
        }

        // The inner store caches what it returns, so a copy is changed, never the original.
        var copy = new TenantConfiguration(source.Id, source.Name, source.NormalizedName);

        if (source.ConnectionStrings != null)
        {
            copy.ConnectionStrings = new ConnectionStrings();
            foreach (var pair in source.ConnectionStrings.Where(p => p.Value != null))
            {
                copy.ConnectionStrings[pair.Key] = _protector.Unprotect(pair.Value!);
            }
        }

        copy.IsActive = source.IsActive && await ProfileIsActiveAsync(source.Id);

        return copy;
    }

    /// <summary>
    /// Whether the tenant's profile says it is switched on; a tenant with no profile is. The row is in
    /// the host database and is read once in a unit of work, however often the tenant is looked up.
    /// </summary>
    private async Task<bool> ProfileIsActiveAsync(Guid tenantId)
    {
        var unitOfWork = _unitsOfWork.Current;
        if (TenantActiveMemo.Get(unitOfWork, tenantId) is { } kept)
        {
            return kept;
        }

        var active = (await _profiles.FindAsync(tenantId))?.IsActive ?? true;
        TenantActiveMemo.Set(unitOfWork, tenantId, active);
        return active;
    }
}
