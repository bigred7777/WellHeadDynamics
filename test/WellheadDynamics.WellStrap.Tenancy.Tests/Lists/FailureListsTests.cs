using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Settings;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Lists;

/// <summary>What failed, and why: two lists a tenant keeps, given a starter set once.</summary>
public class FailureListsTests : WellsTestBase
{
    private static readonly string[] Failed =
    {
        "Rods", "Rod coupling", "Polished rod", "Pump", "Tubing", "Tubing anchor", "Packer", "Wellhead", "Flowline", "Pumping unit", "Motor",
        "Electrical", "Other"
    };

    private static readonly string[] Causes =
    {
        "Corrosion", "Wear", "Fatigue", "Sand or solids", "Scale", "Paraffin", "Gas interference", "Mechanical damage", "Installation", "Unknown"
    };

    private IListsAppService Lists => GetRequiredService<IListsAppService>();

    private async Task<string[]> NamesAsync(ListKind kind) => (await Lists.GetItemsAsync(kind, true)).Items.Select(x => x.Name).ToArray();

    [Fact]
    public async Task A_new_tenant_has_the_starter_failure_lists()
    {
        var tenant = await NewTenantAsync("fail-new");
        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync(ListKind.FailedItem)).ShouldBe(Failed);
            (await NamesAsync(ListKind.FailureCause)).ShouldBe(Causes);
            (await Lists.GetItemsAsync(ListKind.FailedItem, true)).Items.ShouldAllBe(x => x.IsActive);
            (await Lists.GetItemsAsync(ListKind.FailureCause, true)).Items.ShouldAllBe(x => x.IsActive);
        });
    }

    [Fact]
    public async Task An_upgrade_gives_them_to_a_tenant_made_before()
    {
        var tenant = await NewTenantAsync("fail-before");
        await InTenantAsync(tenant, async () =>
        {
            // As a tenant made before this stage is: no entries, and never offered them.
            foreach (var kind in new[] { ListKind.FailedItem, ListKind.FailureCause })
            {
                foreach (var item in (await Lists.GetItemsAsync(kind, true)).Items)
                {
                    await Lists.DeleteItemAsync(item.Id);
                }
            }

            await GetRequiredService<ISettingManager>().SetForTenantAsync(tenant, WellStrapSettings.FailureListsOffered, "false");
        });

        await GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(tenant));

        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync(ListKind.FailedItem)).ShouldBe(Failed);
            (await NamesAsync(ListKind.FailureCause)).ShouldBe(Causes);
        });
    }

    [Fact]
    public async Task A_removed_starter_entry_stays_removed()
    {
        var tenant = await NewTenantAsync("fail-removed");
        await InTenantAsync(tenant, async () =>
        {
            var packer = (await Lists.GetItemsAsync(ListKind.FailedItem, true)).Items.Single(x => x.Name == "Packer");
            await Lists.DeleteItemAsync(packer.Id);
        });

        await GetRequiredService<IDataSeeder>().SeedAsync(new DataSeedContext(tenant));

        await InTenantAsync(tenant, async () =>
        {
            (await NamesAsync(ListKind.FailedItem)).ShouldBe(Failed.Where(x => x != "Packer").ToArray());
            (await NamesAsync(ListKind.FailureCause)).ShouldBe(Causes);
        });
    }
}
