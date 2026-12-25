using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace WellheadDynamics.WellStrap.Identity;

/// <summary>
/// Gives the host a role for the people who answer support: it may read and answer what tenants'
/// people write, and nothing else. It is made once. A host that already has a role of that name, as
/// after the first time, keeps it exactly as its owner left it.
/// </summary>
public class SupportRoleDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    public const string RoleName = "Support";

    /// <summary>Written out because this layer does not see the application's constants; a test holds the two together.</summary>
    private const string SupportPermission = "WellStrap.Support";

    private readonly IdentityRoleManager _roleManager;
    private readonly IIdentityRoleRepository _roles;
    private readonly IPermissionManager _permissions;
    private readonly ILookupNormalizer _normalizer;
    private readonly IGuidGenerator _guids;
    private readonly ICurrentTenant _currentTenant;

    public SupportRoleDataSeedContributor(
        IdentityRoleManager roleManager,
        IIdentityRoleRepository roles,
        IPermissionManager permissions,
        ILookupNormalizer normalizer,
        IGuidGenerator guids,
        ICurrentTenant currentTenant)
    {
        _roleManager = roleManager;
        _roles = roles;
        _permissions = permissions;
        _normalizer = normalizer;
        _guids = guids;
        _currentTenant = currentTenant;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        if (context.TenantId != null)
        {
            return;
        }

        using (_currentTenant.Change(null))
        {
            if (await _roles.FindByNormalizedNameAsync(_normalizer.NormalizeName(RoleName)) != null)
            {
                return;
            }

            (await _roleManager.CreateAsync(new Volo.Abp.Identity.IdentityRole(_guids.Create(), RoleName, tenantId: null))).CheckErrors();
            await _permissions.SetForRoleAsync(RoleName, SupportPermission, true);
        }
    }
}
