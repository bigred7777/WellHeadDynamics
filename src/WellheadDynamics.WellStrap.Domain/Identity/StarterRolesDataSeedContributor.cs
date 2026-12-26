using System.Linq;
using System.Collections.Generic;
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Identity;

/// <summary>
/// Gives a tenant its starter roles, each of them once. A role the tenant already has under the same
/// name, however it is capitalised, is left exactly as it is; and once a tenant has been offered a
/// role it is never added again, so one it deletes stays deleted. The tenant's record of the offer is
/// the names it was offered, so a starter role added to the product later reaches older tenants once.
/// </summary>
public class StarterRolesDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    /// <summary>How the offer was recorded before it listed names: it stood for <see cref="StarterRoles.FirstOffered"/>.</summary>
    private const string OfferedTheFirst = "true";

    private readonly IdentityRoleManager _roleManager;
    private readonly IIdentityRoleRepository _roles;
    private readonly IPermissionManager _permissions;
    private readonly ISettingManager _settings;
    private readonly ILookupNormalizer _normalizer;
    private readonly IGuidGenerator _guids;
    private readonly ICurrentTenant _currentTenant;

    public StarterRolesDataSeedContributor(
        IdentityRoleManager roleManager,
        IIdentityRoleRepository roles,
        IPermissionManager permissions,
        ISettingManager settings,
        ILookupNormalizer normalizer,
        IGuidGenerator guids,
        ICurrentTenant currentTenant)
    {
        _roleManager = roleManager;
        _roles = roles;
        _permissions = permissions;
        _settings = settings;
        _normalizer = normalizer;
        _guids = guids;
        _currentTenant = currentTenant;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        // The host has no wells; these are roles for the people of a tenant.
        if (context.TenantId is not { } tenantId)
        {
            return;
        }

        using (_currentTenant.Change(tenantId))
        {
            var recorded = await _settings.GetOrNullForTenantAsync(WellStrapSettings.StarterRolesOffered, tenantId, fallback: false);
            var offered = new HashSet<string>(
                recorded == OfferedTheFirst
                    ? StarterRoles.FirstOffered
                    : (recorded ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
            var due = StarterRoles.All.Where(x => !offered.Contains(x.Name)).ToList();
            foreach (var starter in due)
            {
                offered.Add(starter.Name);
                if (await _roles.FindByNormalizedNameAsync(_normalizer.NormalizeName(starter.Name)) != null)
                {
                    continue;
                }

                var role = new Volo.Abp.Identity.IdentityRole(_guids.Create(), starter.Name, tenantId) { IsPublic = true };
                (await _roleManager.CreateAsync(role)).CheckErrors();
                foreach (var permission in starter.Permissions)
                {
                    await _permissions.SetForRoleAsync(starter.Name, permission, true);
                }
            }

            await GiveLaterPermissionsAsync(tenantId);
            if (due.Count == 0)
            {
                return;
            }

            await _settings.SetForTenantAsync(tenantId, WellStrapSettings.StarterRolesOffered, string.Join('|', offered.OrderBy(x => x, StringComparer.Ordinal)));
        }
    }

    /// <summary>
    /// Gives the starter roles that still exist under their names each permission added since, once per
    /// tenant. A role made a moment ago already has it, and giving it again changes nothing.
    /// </summary>
    private async Task GiveLaterPermissionsAsync(Guid tenantId)
    {
        var recorded = await _settings.GetOrNullForTenantAsync(WellStrapSettings.StarterPermissionsOffered, tenantId, fallback: false);
        var given = new HashSet<string>((recorded ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.Ordinal);
        var due = StarterRoles.Later.Where(x => !given.Contains(x.Permission)).ToList();
        if (due.Count == 0)
        {
            return;
        }

        foreach (var later in due)
        {
            given.Add(later.Permission);
            foreach (var name in later.Roles)
            {
                var role = await _roles.FindByNormalizedNameAsync(_normalizer.NormalizeName(name));
                if (role != null)
                {
                    await _permissions.SetForRoleAsync(role.Name, later.Permission, true);
                }
            }
        }

        await _settings.SetForTenantAsync(tenantId, WellStrapSettings.StarterPermissionsOffered, string.Join('|', given.OrderBy(x => x, StringComparer.Ordinal)));
    }
}
