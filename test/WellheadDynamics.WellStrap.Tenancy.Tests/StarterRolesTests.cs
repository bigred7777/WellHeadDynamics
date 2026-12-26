using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Settings;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>The roles a tenant starts with besides its administrator, and that an upgrade never disturbs a tenant's own.</summary>
public class StarterRolesTests : WellsTestBase
{
    private static readonly string[] Names = { "Pumper", "Foreman", "Engineer", "Production clerk", "Read only" };

    private IIdentityRoleRepository Roles => GetRequiredService<IIdentityRoleRepository>();
    private IdentityRoleManager RoleManager => GetRequiredService<IdentityRoleManager>();
    private IPermissionManager Grants => GetRequiredService<IPermissionManager>();

    private Task SeedAgainAsync(Guid? tenantId) => GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(tenantId));

    private async Task<string[]> NamesAsync() => (await Roles.GetListAsync()).Select(x => x.Name).OrderBy(x => x).ToArray();

    private async Task<string[]> GrantedAsync(string role) =>
        (await Grants.GetAllForRoleAsync(role)).Where(x => x.IsGranted && x.Name.StartsWith("WellStrap.")).Select(x => x.Name).OrderBy(x => x).ToArray();

    private async Task DeleteAsync(string name) =>
        (await RoleManager.DeleteAsync(await Roles.FindByNormalizedNameAsync(name.ToUpperInvariant()) ?? throw new InvalidOperationException(name))).Succeeded.ShouldBeTrue();

    private Task ForgetOfferedAsync(Guid tenant) =>
        GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, WellStrapSettings.StarterRolesOffered, null);

    [Theory]
    [InlineData(TenantTier.Shared)]
    [InlineData(TenantTier.Dedicated)]
    public async Task A_new_tenant_has_the_starter_roles_with_their_permissions(TenantTier tier)
    {
        var tenant = await NewTenantAsync($"sr-new-{tier}".ToLowerInvariant(), tier);
        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync()).ShouldBe(new[] { "admin", "Engineer", "Foreman", "Production clerk", "Pumper", "Read only" }, ignoreOrder: true);

            // A foreman is a pumper who may also change a well's status.
            (await GrantedAsync("Foreman")).ShouldBe(
                (await GrantedAsync("Pumper")).Append(WellStrapPermissions.Wells.Status), ignoreOrder: true);
            (await GrantedAsync("Pumper")).ShouldNotContain(WellStrapPermissions.Wells.Status);

            (await GrantedAsync("Pumper")).ShouldBe(new[]
            {
                WellStrapPermissions.Gauging.Default, WellStrapPermissions.Gauging.Enter, WellStrapPermissions.Production.Default,
                WellStrapPermissions.Wells.Default, WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Reports, WellStrapPermissions.Messages
            }, ignoreOrder: true);
            (await GrantedAsync("Engineer")).ShouldBe(new[]
            {
                WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default, WellStrapPermissions.Wells.Default,
                WellStrapPermissions.Wells.Delete, WellStrapPermissions.Wells.Edit, WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Status,
                WellStrapPermissions.Reports, WellStrapPermissions.JobCosts.Default, WellStrapPermissions.JobCosts.Edit, WellStrapPermissions.Messages
            }, ignoreOrder: true);
            (await GrantedAsync("Production clerk")).ShouldBe(new[]
            {
                WellStrapPermissions.Gauging.Default, WellStrapPermissions.Gauging.Close, WellStrapPermissions.Gauging.Enter,
                WellStrapPermissions.Production.Default, WellStrapPermissions.Wells.Default, WellStrapPermissions.Reports,
                WellStrapPermissions.JobCosts.Default, WellStrapPermissions.Messages
            }, ignoreOrder: true);
            (await GrantedAsync("Read only")).ShouldBe(new[]
            {
                WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default, WellStrapPermissions.Wells.Default, WellStrapPermissions.Reports,
                WellStrapPermissions.Messages
            }, ignoreOrder: true);

            // Money is not for everyone: the pumper and the read-only role see no job costs.
            (await GrantedAsync("Pumper")).ShouldNotContain(x => x.StartsWith(WellStrapPermissions.JobCosts.Default));
            (await GrantedAsync("Read only")).ShouldNotContain(x => x.StartsWith(WellStrapPermissions.JobCosts.Default));
            (await GrantedAsync("admin")).ShouldContain(WellStrapPermissions.JobCosts.Edit);

            // None of them is given anything outside WellStrap's own permissions: no users, no roles.
            foreach (var name in Names)
            {
                (await Grants.GetAllForRoleAsync(name)).Count(x => x.IsGranted).ShouldBe((await GrantedAsync(name)).Length);
                (await Roles.FindByNormalizedNameAsync(name.ToUpperInvariant()))!.IsStatic.ShouldBeFalse();
            }
        });
    }

    [Fact]
    public async Task Seeding_again_adds_nothing()
    {
        var tenant = await NewTenantAsync("sr-again");
        await SeedAgainAsync(tenant);
        await SeedAgainAsync(tenant);
        await InTenantAsync(tenant, async () => (await NamesAsync()).Length.ShouldBe(6));
    }

    [Fact]
    public async Task A_role_the_tenant_already_has_is_left_alone()
    {
        var tenant = await NewTenantAsync("sr-own");
        await InTenantAsync(tenant, async () =>
        {
            foreach (var name in Names)
            {
                await DeleteAsync(name);
            }

            // The tenant made its own pumper before the upgrade, spelled its own way, with less than the starter role.
            (await RoleManager.CreateAsync(new IdentityRole(Guid.NewGuid(), "pumper", tenant))).Succeeded.ShouldBeTrue();
            await Grants.SetForRoleAsync("pumper", WellStrapPermissions.Wells.Default, true);
            await ForgetOfferedAsync(tenant);
        });

        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync()).ShouldBe(new[] { "admin", "Engineer", "Foreman", "Production clerk", "pumper", "Read only" }, ignoreOrder: true);
            (await GrantedAsync("pumper")).ShouldBe(new[] { WellStrapPermissions.Wells.Default });
        });
    }

    /// <summary>A tenant as it was before the Foreman role existed: the first four roles, offered and recorded the old way.</summary>
    private async Task<Guid> OlderTenantAsync(string name)
    {
        var tenant = await NewTenantAsync(name);
        await InTenantAsync(tenant, async () =>
        {
            await DeleteAsync("Foreman");
            await Grants.SetForRoleAsync("Engineer", WellStrapPermissions.Wells.Status, false);
            await GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, WellStrapSettings.StarterRolesOffered, "true");
        });
        return tenant;
    }

    [Fact]
    public async Task A_tenant_offered_the_first_four_gains_foreman_once()
    {
        var tenant = await OlderTenantAsync("sr-older");
        await InTenantAsync(tenant, () => DeleteAsync("Read only"));

        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () =>
        {
            // Foreman comes; the role it deleted long ago does not come back; the roles it has are not touched.
            (await NamesAsync()).ShouldBe(new[] { "admin", "Engineer", "Foreman", "Production clerk", "Pumper" }, ignoreOrder: true);
            (await GrantedAsync("Foreman")).ShouldContain(WellStrapPermissions.Wells.Status);
            (await GrantedAsync("Engineer")).ShouldNotContain(WellStrapPermissions.Wells.Status);
            await DeleteAsync("Foreman");
        });

        // Deleted after it was offered, it stays deleted.
        await SeedAgainAsync(tenant);
        await InTenantAsync(tenant, async () => (await NamesAsync()).ShouldNotContain("Foreman"));
    }

    [Fact]
    public async Task A_role_already_named_foreman_is_left_alone()
    {
        var tenant = await OlderTenantAsync("sr-own-foreman");
        await InTenantAsync(tenant, async () =>
        {
            (await RoleManager.CreateAsync(new IdentityRole(Guid.NewGuid(), "FOREMAN", tenant))).Succeeded.ShouldBeTrue();
            await Grants.SetForRoleAsync("FOREMAN", WellStrapPermissions.Wells.Default, true);
        });

        await SeedAgainAsync(tenant);
        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync()).Count(x => x.Equals("foreman", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
            (await GrantedAsync("FOREMAN")).ShouldBe(new[] { WellStrapPermissions.Wells.Default });
        });
    }

    [Fact]
    public async Task A_deleted_starter_role_is_not_restored()
    {
        var tenant = await NewTenantAsync("sr-deleted");
        await InTenantAsync(tenant, () => DeleteAsync("Read only"));

        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () => (await NamesAsync()).ShouldNotContain("Read only"));
    }

    [Fact]
    public async Task The_host_gets_no_starter_roles()
    {
        await SeedAgainAsync(null);
        await WithUnitOfWorkAsync(async () => (await NamesAsync()).Intersect(Names).ShouldBeEmpty());
    }

    [Fact]
    public void The_starter_roles_are_the_four_named_in_the_design()
    {
        StarterRoles.All.Select(x => x.Name).ShouldBe(Names);
        StarterRoles.All.SelectMany(x => x.Permissions).ShouldNotContain(WellStrapPermissions.Setup);
        StarterRoles.All.SelectMany(x => x.Permissions).ShouldNotContain(WellStrapPermissions.DemoData);
    }

    private Task ForgetPermissionsOfferedAsync(Guid tenant) =>
        GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, WellStrapSettings.StarterPermissionsOffered, null);

    /// <summary>A tenant from before Messages: it has the roles, and none of them holds the permission.</summary>
    private async Task<Guid> TenantFromBeforeMessagesAsync(string name)
    {
        var tenant = await NewTenantAsync(name);
        await InTenantAsync(tenant, async () =>
        {
            foreach (var role in Names)
            {
                await Grants.SetForRoleAsync(role, WellStrapPermissions.Messages, false);
            }
        });
        await ForgetPermissionsOfferedAsync(tenant);
        return tenant;
    }

    [Fact]
    public async Task Every_starter_role_of_a_new_tenant_may_use_Messages()
    {
        var tenant = await NewTenantAsync("sr-messages-new");
        await InTenantAsync(tenant, async () =>
        {
            foreach (var role in Names.Append("admin"))
            {
                (await GrantedAsync(role)).ShouldContain(WellStrapPermissions.Messages, role);
            }
        });
    }

    [Fact]
    public async Task A_tenant_from_before_Messages_is_given_it_on_its_starter_roles_once()
    {
        var tenant = await TenantFromBeforeMessagesAsync("sr-messages-once");
        await InTenantAsync(tenant, async () =>
        {
            await DeleteAsync("Read only");
            (await RoleManager.CreateAsync(new IdentityRole(Guid.NewGuid(), "Our own", tenant))).Succeeded.ShouldBeTrue();
        });

        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () =>
        {
            foreach (var role in Names.Where(x => x != "Read only"))
            {
                (await GrantedAsync(role)).ShouldContain(WellStrapPermissions.Messages, role);
            }

            // A role the tenant deleted is not brought back for this, and one it made itself is not touched.
            (await NamesAsync()).ShouldNotContain("Read only");
            (await GrantedAsync("Our own")).ShouldBeEmpty();

            // Taken away by the tenant afterwards, it stays away.
            await Grants.SetForRoleAsync("Pumper", WellStrapPermissions.Messages, false);
        });

        await SeedAgainAsync(tenant);

        await InTenantAsync(tenant, async () =>
        {
            (await GrantedAsync("Pumper")).ShouldNotContain(WellStrapPermissions.Messages);
            (await GrantedAsync("Foreman")).ShouldContain(WellStrapPermissions.Messages);
        });
    }
}
