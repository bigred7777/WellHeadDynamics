using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Importing;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Importing;

/// <summary>What an organization has, read for the check.</summary>
public class ImportWorldLoaderTests : WellsTestBase
{
    [Fact]
    public async Task It_holds_what_the_tenant_has_and_nothing_of_another()
    {
        var tenant = await NewTenantAsync("iw-one");
        var other = await NewTenantAsync("iw-other");
        await InTenantAsync(other, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "99");
        });

        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "7");

            var world = await GetRequiredService<ImportWorldLoader>().LoadAsync();

            world.Operators.Select(x => x.Id).ShouldBe(new[] { b.OperatorId });
            world.Leases.Select(x => (x.Id, x.OperatorId, x.Name)).OrderBy(x => x.Name).ShouldBe(new[] { (b.LeaseId, b.OperatorId, "Arroyo State"), (b.Lease2Id, b.OperatorId, "Bluff Unit") });
            world.Batteries.Select(x => (x.Id, x.Name, x.IsActive)).OrderBy(x => x.Name).ShouldBe(new[] { (b.BatteryId, "Arroyo Central", true), (b.Battery2Id, "Bluff North", true) });
            world.Statuses.ShouldContain(x => x.Id == b.Active && x.IsActive);
            world.Statuses.ShouldContain(x => x.Id == b.ShutIn);
            world.Classes.ShouldNotBeEmpty();
            world.LiftTypes.ShouldNotBeEmpty();
            world.Routes.ShouldContain(x => x.Id == b.RouteId);
            world.Wells.Single().ShouldBe(new WorldWell(well.LeaseId, "7", well.ApiWellPart));
        });
    }
}
