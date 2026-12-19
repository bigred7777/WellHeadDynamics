using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.TenantManagement;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Tenants;

[Authorize(WellStrapPermissions.Tenants.Default)]
public class TenantAdminAppService : WellStrapAppService, ITenantAdminAppService
{
    /// <summary>Shown in place of a connection string that the current encryption passphrase cannot read.</summary>
    public const string Unreadable = "Cannot be read with this encryption passphrase. Give it again.";

    private readonly ITenantRepository _tenantRepository;
    private readonly ITenantManager _tenantManager;
    private readonly ITenantProfileRepository _profiles;
    private readonly ConnectionStringProtector _protector;
    private readonly ITenantDatabaseConnectionTester _connectionTester;
    private readonly TenantDatabaseProvisioner _provisioner;

    public TenantAdminAppService(
        ITenantRepository tenantRepository,
        ITenantManager tenantManager,
        ITenantProfileRepository profiles,
        ConnectionStringProtector protector,
        ITenantDatabaseConnectionTester connectionTester,
        TenantDatabaseProvisioner provisioner)
    {
        _tenantRepository = tenantRepository;
        _tenantManager = tenantManager;
        _profiles = profiles;
        _protector = protector;
        _connectionTester = connectionTester;
        _provisioner = provisioner;
    }

    public async Task<ListResultDto<TenantAdminDto>> GetListAsync()
    {
        using (CurrentTenant.Change(null))
        {
            var tenants = await _tenantRepository.GetListAsync(includeDetails: true);
            var profiles = (await _profiles.GetListAsync()).ToDictionary(p => p.Id);
            var zones = new Dictionary<Guid, string?>();
            foreach (var tenant in tenants)
            {
                using (CurrentTenant.Change(tenant.Id))
                {
                    var name = await TenantClock.SetZoneNameAsync();
                    zones[tenant.Id] = TenantClock.Find(name) == null ? null : name;
                }
            }

            return new ListResultDto<TenantAdminDto>(tenants
                .OrderBy(t => t.Name)
                .Select(t => ToDto(t, profiles.GetValueOrDefault(t.Id), zones[t.Id]))
                .ToList());
        }
    }

    /// <summary>
    /// The tenant record is saved and committed before its database is set up,
    /// because setting up reads the tenant back. If setting up fails, the record
    /// is removed again, so a failed creation leaves no tenant behind.
    /// </summary>
    [Authorize(WellStrapPermissions.Tenants.Manage)]
    [UnitOfWork(IsDisabled = true)]
    public async Task<TenantAdminDto> CreateAsync(CreateTenantDto input)
    {
        var connectionString = input.ConnectionString?.Trim();
        var hasConnectionString = !string.IsNullOrEmpty(connectionString);

        if (input.Tier == TenantTier.Dedicated && !hasConnectionString)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Tenant.ConnectionStringRequired);
        }

        if (input.Tier == TenantTier.Shared && hasConnectionString)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Tenant.ConnectionStringNotAllowed);
        }

        // A zone the server does not know is refused before anything is made.
        var zone = string.IsNullOrWhiteSpace(input.TimeZone) ? null : TimeZoneAppService.Known(input.TimeZone);

        if (input.Tier == TenantTier.Dedicated)
        {
            await EnsureReachableAsync(connectionString!);
        }

        Tenant tenant;
        TenantProfile profile;
        using (CurrentTenant.Change(null))
        using (var uow = UnitOfWorkManager.Begin(requiresNew: true))
        {
            tenant = await _tenantManager.CreateAsync(input.Name);
            if (input.Tier == TenantTier.Dedicated)
            {
                tenant.SetDefaultConnectionString(_protector.Protect(connectionString!));
            }

            await _tenantRepository.InsertAsync(tenant);
            profile = new TenantProfile(tenant.Id, input.Tier);
            await _profiles.InsertAsync(profile);
            await uow.CompleteAsync();
        }

        try
        {
            await _provisioner.ProvisionAsync(tenant.Id, input.Tier, input.AdminEmailAddress, input.AdminPassword);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Setting up the database for tenant {TenantName} failed. The tenant is being removed.",
                input.Name);
            await RemoveAsync(tenant.Id);
            throw new BusinessException(WellStrapDomainErrorCodes.Tenant.ProvisioningFailed);
        }

        if (zone != null)
        {
            using (CurrentTenant.Change(tenant.Id))
            {
                await TenantClock.SetZoneAsync(zone);
            }
        }

        return ToDto(tenant, profile, zone);
    }

    [Authorize(WellStrapPermissions.Tenants.Manage)]
    public async Task<ConnectionTestResultDto> TestConnectionAsync(TestConnectionDto input)
    {
        var result = await _connectionTester.TestAsync(input.ConnectionString.Trim());
        return new ConnectionTestResultDto { Succeeded = result.Succeeded, Error = result.Error };
    }

    [Authorize(WellStrapPermissions.Tenants.Manage)]
    public async Task UpdateConnectionStringAsync(Guid id, UpdateConnectionStringDto input)
    {
        using (CurrentTenant.Change(null))
        {
            var tenant = await _tenantRepository.GetAsync(id);
            var profile = await _profiles.FindAsync(id);

            if (TierOf(tenant, profile) != TenantTier.Dedicated)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Tenant.ConnectionStringNotAllowed);
            }

            var connectionString = input.ConnectionString.Trim();
            await EnsureReachableAsync(connectionString);

            tenant.SetDefaultConnectionString(_protector.Protect(connectionString));
            await _tenantRepository.UpdateAsync(tenant);
        }
    }

    [Authorize(WellStrapPermissions.Tenants.Manage)]
    public Task ActivateAsync(Guid id) => SetActiveAsync(id, true);

    [Authorize(WellStrapPermissions.Tenants.Manage)]
    public Task DeactivateAsync(Guid id) => SetActiveAsync(id, false);

    private async Task SetActiveAsync(Guid id, bool isActive)
    {
        using (CurrentTenant.Change(null))
        {
            var tenant = await _tenantRepository.GetAsync(id);
            var profile = await _profiles.FindAsync(id);
            var isNew = profile == null;
            profile ??= new TenantProfile(id, TierOf(tenant, null));

            if (isActive)
            {
                profile.Activate();
            }
            else
            {
                profile.Deactivate();
            }

            if (isNew)
            {
                await _profiles.InsertAsync(profile);
            }
            else
            {
                await _profiles.UpdateAsync(profile);
            }
        }
    }

    private async Task EnsureReachableAsync(string connectionString)
    {
        var result = await _connectionTester.TestAsync(connectionString);
        if (!result.Succeeded)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Tenant.ConnectionFailed)
                .WithData("Reason", result.Error ?? "");
        }
    }

    private async Task RemoveAsync(Guid tenantId)
    {
        using (CurrentTenant.Change(null))
        using (var uow = UnitOfWorkManager.Begin(requiresNew: true))
        {
            var tenant = await _tenantRepository.FindAsync(tenantId);
            if (tenant != null)
            {
                await _tenantRepository.HardDeleteAsync(tenant);
            }

            if (await _profiles.FindAsync(tenantId) != null)
            {
                await _profiles.DeleteAsync(tenantId);
            }

            await uow.CompleteAsync();
        }
    }

    /// <summary>A tenant made before profiles existed has none; its tier follows from whether it has a connection string.</summary>
    private static TenantTier TierOf(Tenant tenant, TenantProfile? profile)
    {
        return profile?.Tier
               ?? (tenant.FindDefaultConnectionString() == null ? TenantTier.Shared : TenantTier.Dedicated);
    }

    private TenantAdminDto ToDto(Tenant tenant, TenantProfile? profile, string? zone = null)
    {
        var stored = tenant.FindDefaultConnectionString();

        return new TenantAdminDto
        {
            Id = tenant.Id,
            Name = tenant.Name,
            Tier = TierOf(tenant, profile),
            IsActive = profile?.IsActive ?? true,
            TimeZone = zone,
            TimeZoneDisplay = zone == null ? null : ZoneRules.DisplayName(zone),
            ServerTimeZone = TenantClock.ServerZoneName,
            MaskedConnectionString = stored == null ? "" : Masked(stored)
        };
    }

    /// <summary>
    /// One tenant's connection string written under another passphrase must not stop the list
    /// from opening: the list is where it is put right.
    /// </summary>
    private string Masked(string stored)
    {
        try
        {
            return ConnectionStringMasker.Mask(_protector.Unprotect(stored));
        }
        catch (Exception)
        {
            return Unreadable;
        }
    }
}
