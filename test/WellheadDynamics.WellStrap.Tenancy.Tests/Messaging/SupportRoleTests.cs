using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Permissions;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Messaging;

/// <summary>The host-side role for the people who answer support, and the two permissions of this stage.</summary>
public class SupportRoleTests : WellsTestBase
{
    private IIdentityRoleRepository Roles => GetRequiredService<IIdentityRoleRepository>();
    private IPermissionManager Grants => GetRequiredService<IPermissionManager>();
    private Task SeedHostAsync() => GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(null));

    private async Task<string[]> GrantedAsync(string role) =>
        (await Grants.GetAllForRoleAsync(role)).Where(x => x.IsGranted).Select(x => x.Name).OrderBy(x => x).ToArray();

    [Fact]
    public async Task The_two_permissions_are_each_on_their_own_side()
    {
        var definitions = GetRequiredService<IPermissionDefinitionManager>();

        (await definitions.GetAsync(WellStrapPermissions.Messages)).MultiTenancySide.ShouldBe(MultiTenancySides.Tenant);
        (await definitions.GetAsync(WellStrapPermissions.Support)).MultiTenancySide.ShouldBe(MultiTenancySides.Host);
    }

    [Fact]
    public async Task The_host_has_a_Support_role_that_holds_Support_and_nothing_else()
    {
        await SeedHostAsync();
        await SeedHostAsync();

        var roles = (await Roles.GetListAsync()).Where(x => x.Name == SupportRoleDataSeedContributor.RoleName).ToList();
        roles.Count.ShouldBe(1);
        roles[0].TenantId.ShouldBeNull();
        (await GrantedAsync("Support")).ShouldBe(new[] { WellStrapPermissions.Support });
        // The host's administrator can answer too.
        (await GrantedAsync("admin")).ShouldContain(WellStrapPermissions.Support);
    }

    [Fact]
    public async Task What_the_owner_did_with_the_role_is_left_alone()
    {
        await SeedHostAsync();
        await Grants.SetForRoleAsync("Support", WellStrapPermissions.Tenants.Default, true);
        await Grants.SetForRoleAsync("Support", WellStrapPermissions.Support, false);

        await SeedHostAsync();

        (await GrantedAsync("Support")).ShouldBe(new[] { WellStrapPermissions.Tenants.Default });
    }

    [Fact]
    public async Task A_tenant_gets_no_Support_role()
    {
        var tenant = await NewTenantAsync("sup-role-tenant");
        await InTenantAsync(tenant, async () => (await Roles.GetListAsync()).ShouldNotContain(x => x.Name == "Support"));
    }
}
