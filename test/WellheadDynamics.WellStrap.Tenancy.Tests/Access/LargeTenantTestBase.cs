using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>What a large generated tenant holds, for the tests that measure against it.</summary>
public sealed record LargeTenantFacts(Guid RouteId, Guid LeaseOfMostId, int Wells, int OnRoute, int OnLeaseOfMost);

/// <summary>
/// Builds a large tenant through the product's own records and the database library, with no SQL of
/// its own, so that it runs the same on any database. It is slower than copying rows inside the
/// database, which the SQLite-only tests do, and is meant for the check that runs on SQL Server.
/// </summary>
public abstract class LargeTenantTestBase : AccessTestBase
{
    public const int OnRoute = 40;
    public const int OffLeaseOfMost = 25;
    private const int Batch = 1000;

    /// <summary>
    /// Wells with one completion and three history rows each. The first forty stand on route A and
    /// battery 1 today, having come from route B; the next forty stood on route A once and left; the
    /// rest never did. All but the last twenty-five are on the second lease. It works in whichever
    /// tenant is current, and gives that tenant its pick lists, operator, leases and the rest first unless handed ones that are there.
    /// </summary>
    protected async Task<LargeTenantFacts> BuildLargeTenantAsync(int wells, Basics? existing = null)
    {
        var basics = existing;
        if (basics == null)
        {
            await WithUnitOfWorkAsync(() => GetRequiredService<WellheadDynamics.WellStrap.Lists.DefaultListsDataSeedContributor>()
                .SeedAsync(new Volo.Abp.Data.DataSeedContext(CurrentTenant.Id)));
            await WithUnitOfWorkAsync(async () => basics = await SeedBasicsAsync());
        }

        var b = basics!;
        var tenant = CurrentTenant.Id;
        var today = GetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>().Today;
        var elsewhere = new AssignmentValues(b.Active, b.Oil, b.Rod, b.Battery2Id, ForemanId: b.Foreman2Id, RouteId: b.Route2Id);
        var here = new AssignmentValues(b.Active, b.Oil, b.Rod, b.BatteryId, ForemanId: b.ForemanId, RouteId: b.RouteId);

        for (var start = 0; start < wells; start += Batch)
        {
            var from = start;
            await WithUnitOfWorkAsync(async () =>
            {
                var newWells = new List<Well>();
                var newCompletions = new List<Completion>();
                for (var i = from; i < Math.Min(from + Batch, wells); i++)
                {
                    var onLeaseOfMost = i < wells - OffLeaseOfMost;
                    var well = new Well(Guid.NewGuid(), Guid.NewGuid(), onLeaseOfMost ? b.Lease2Id : b.LeaseId, $"G{i + 1}", null, tenant);
                    var completion = new Completion(Guid.NewGuid(), well.Id, well.Wellbores.First().Id, 1, tenant);
                    completion.RecordChange(Guid.NewGuid(), new DateOnly(2020, 1, 1), i >= OnRoute && i < 2 * OnRoute ? elsewhere with { RouteId = b.RouteId } : elsewhere, today);
                    completion.RecordChange(Guid.NewGuid(), new DateOnly(2021, 1, 1), elsewhere, today);
                    completion.RecordChange(Guid.NewGuid(), new DateOnly(2022, 1, 1), i < OnRoute ? here : elsewhere, today);
                    newWells.Add(well);
                    newCompletions.Add(completion);
                }

                await GetRequiredService<IRepository<Well, Guid>>().InsertManyAsync(newWells, autoSave: true);
                await GetRequiredService<IRepository<Completion, Guid>>().InsertManyAsync(newCompletions, autoSave: true);
            });
        }

        return new LargeTenantFacts(b.RouteId, b.Lease2Id, wells, OnRoute, wells - OffLeaseOfMost);
    }

    /// <summary>
    /// A well with one completion and one history row, put in with inserts alone and read back by
    /// nothing, so that it also works on a database that is one migration behind the product.
    /// </summary>
    protected async Task<Guid> InsertBareCompletionAsync(Basics b, string number, DateOnly firstDay)
    {
        var tenant = CurrentTenant.Id;
        var well = new Well(Guid.NewGuid(), Guid.NewGuid(), b.LeaseId, number, null, tenant);
        var completion = new Completion(Guid.NewGuid(), well.Id, well.Wellbores.First().Id, 1, tenant);
        completion.RecordChange(Guid.NewGuid(), firstDay, new AssignmentValues(b.Active, b.Oil, b.Rod, b.BatteryId), firstDay);
        await GetRequiredService<IRepository<Well, Guid>>().InsertAsync(well, autoSave: true);
        await GetRequiredService<IRepository<Completion, Guid>>().InsertAsync(completion, autoSave: true);
        return completion.Id;
    }
}
