using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Tenants;

public class TenantProfileRepository : ITenantProfileRepository, ITransientDependency
{
    private readonly IRepository<TenantProfile, Guid> _repository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IUnitOfWorkManager _unitsOfWork;

    public TenantProfileRepository(IRepository<TenantProfile, Guid> repository, ICurrentTenant currentTenant, IUnitOfWorkManager unitsOfWork)
    {
        _repository = repository;
        _currentTenant = currentTenant;
        _unitsOfWork = unitsOfWork;
    }

    /// <summary>A profile is being written: what this unit of work kept about that tenant no longer holds.</summary>
    private void Forget(Guid tenantId) => TenantActiveMemo.Forget(_unitsOfWork.Current, tenantId);

    public async Task<TenantProfile?> FindAsync(Guid tenantId)
    {
        using (_currentTenant.Change(null))
        {
            return await _repository.FindAsync(tenantId);
        }
    }

    public async Task<List<TenantProfile>> GetListAsync()
    {
        using (_currentTenant.Change(null))
        {
            return await _repository.GetListAsync();
        }
    }

    public async Task<long> GetCountAsync()
    {
        using (_currentTenant.Change(null))
        {
            return await _repository.GetCountAsync();
        }
    }

    public async Task InsertAsync(TenantProfile profile, bool autoSave = false)
    {
        Forget(profile.Id);
        using (_currentTenant.Change(null))
        {
            await _repository.InsertAsync(profile, autoSave);
        }
    }

    public async Task UpdateAsync(TenantProfile profile, bool autoSave = false)
    {
        Forget(profile.Id);
        using (_currentTenant.Change(null))
        {
            await _repository.UpdateAsync(profile, autoSave);
        }
    }

    public async Task DeleteAsync(Guid tenantId, bool autoSave = false)
    {
        Forget(tenantId);
        using (_currentTenant.Change(null))
        {
            await _repository.DeleteAsync(tenantId, autoSave);
        }
    }
}
