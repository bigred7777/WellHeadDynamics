using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>Creates tenants for tests of the tenant-side records.</summary>
public abstract class WellsTestBase : WellStrapTenancyTestBase
{
    private ITenantAdminAppService TenantAdmin => GetRequiredService<ITenantAdminAppService>();

    protected TestPermissions Permissions => GetRequiredService<TestPermissions>();

    protected async Task<Guid> NewTenantAsync(string name, TenantTier tier = TenantTier.Shared)
    {
        var tenant = await TenantAdmin.CreateAsync(new CreateTenantDto
        {
            Name = name,
            Tier = tier,
            ConnectionString = tier == TenantTier.Dedicated ? Databases.NewTenantConnectionString(name) : null,
            AdminEmailAddress = $"admin@{name}.test",
            AdminPassword = "1q2w3E*"
        });
        return tenant.Id;
    }

    /// <summary>
    /// A tenant that has had a full demo load, in this test's own host database.
    /// The load is run once per test run; later tests start from a copy of it.
    /// Tests of the load itself run their own.
    /// </summary>
    protected async Task<Guid> LoadedDemoTenantAsync()
    {
        var today = GetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>().Today;

        await SharedDemoLoad.Gate.WaitAsync();
        try
        {
            if (!SharedDemoLoad.IsReadyFor(today))
            {
                var tenant = await NewTenantAsync("demo-shared");
                await InTenantAsync(tenant, () => GetRequiredService<global::WellheadDynamics.WellStrap.DemoData.IDemoDataAppService>().LoadAsync());
                SharedDemoLoad.Keep(Databases.HostConnectionString, tenant, today);
                return tenant;
            }
        }
        finally
        {
            SharedDemoLoad.Gate.Release();
        }

        SharedDemoLoad.CopyInto(Databases.HostConnectionString);
        return SharedDemoLoad.TenantId;
    }

    /// <summary>
    /// Gives a tenant a time zone. Without one a tenant runs on this machine's zone, so a test whose
    /// answer depends on the zone, such as hours across a night the clocks change, sets one.
    /// </summary>
    protected Task SetZoneAsync(Guid tenantId, string zone) =>
        Volo.Abp.SettingManagement.TenantSettingManagerExtensions.SetForTenantAsync(
            GetRequiredService<Volo.Abp.SettingManagement.ISettingManager>(), tenantId, Volo.Abp.Timing.TimingSettingNames.TimeZone, zone);

    protected async Task InTenantAsync(Guid tenantId, Func<Task> action)
    {
        using (CurrentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(action);
        }
    }

    /// <summary>Ids of the records most well tests need. Created by <see cref="SeedBasicsAsync"/> inside a tenant.</summary>
    protected record Basics(
        Guid OperatorId, Guid LeaseId, Guid Lease2Id, Guid BatteryId, Guid Battery2Id,
        Guid Active, Guid ShutIn, Guid Oil, Guid Injection, Guid Rod,
        Guid ForemanId, Guid Foreman2Id, Guid RouteId, Guid Route2Id, Guid FieldId, Guid GroupId)
    {
        public AssignmentValues ActiveValues => new(Active, Oil, Rod, BatteryId, ForemanId: ForemanId, RouteId: RouteId);
    }

    protected async Task<Basics> SeedBasicsAsync()
    {
        var operators = GetRequiredService<IOperatorsAppService>();
        var leases = GetRequiredService<ILeasesAppService>();
        var batteries = GetRequiredService<IBatteriesAppService>();
        var lists = GetRequiredService<IListsAppService>();

        var op = await operators.CreateAsync(new SaveOperatorDto { Name = "Juniper Basin Oil" });
        var lease = await leases.CreateAsync(new SaveLeaseDto { OperatorId = op.Id, Name = "Arroyo State" });
        var lease2 = await leases.CreateAsync(new SaveLeaseDto { OperatorId = op.Id, Name = "Bluff Unit" });
        var battery = await batteries.CreateAsync(new SaveBatteryDto { OperatorId = op.Id, Name = "Arroyo Central" });
        var battery2 = await batteries.CreateAsync(new SaveBatteryDto { OperatorId = op.Id, Name = "Bluff North" });
        var statuses = (await lists.GetStatusesAsync()).Items;
        var classes = (await lists.GetClassesAsync()).Items;
        var lifts = (await lists.GetLiftTypesAsync()).Items;

        async Task<Guid> Item(ListKind kind, string name) =>
            (await lists.CreateItemAsync(new SaveListItemDto { Kind = kind, Name = name })).Id;

        return new Basics(
            op.Id, lease.Id, lease2.Id, battery.Id, battery2.Id,
            statuses.Single(x => x.Code == "A").Id,
            statuses.Single(x => x.Code == "SI").Id,
            classes.Single(x => x.Code == "OIL").Id,
            classes.Single(x => x.Code == "WIW").Id,
            lifts.Single(x => x.Code == "ROD").Id,
            await Item(ListKind.Foreman, "Dana Ortiz"),
            await Item(ListKind.Foreman, "Lee Tran"),
            await Item(ListKind.Route, "Route A"),
            await Item(ListKind.Route, "Route B"),
            await Item(ListKind.Field, "Juniper Draw"),
            await Item(ListKind.WellGroup, "Core"));
    }

    /// <summary>Inserts a well with one wellbore and one completion through the domain managers.</summary>
    protected async Task<(Well well, Completion completion)> AddWellAsync(
        Basics basics, string number, AssignmentValues? values = null, string? api = null, Guid? leaseId = null,
        DateOnly? effective = null)
    {
        var wells = GetRequiredService<IRepository<Well, Guid>>();
        var completions = GetRequiredService<IRepository<Completion, Guid>>();
        var well = await GetRequiredService<WellManager>().CreateAsync(leaseId ?? basics.LeaseId, number, api);
        await wells.InsertAsync(well, autoSave: true);
        var completion = await GetRequiredService<CompletionManager>().CreateAsync(
            well, well.Wellbores.First().Id, null, effective ?? new DateOnly(2024, 1, 1), values ?? basics.ActiveValues);
        await completions.InsertAsync(completion, autoSave: true);
        return (well, completion);
    }

    /// <summary>
    /// Gives the completion interests from a day: its first record's, unless a day is given. An entry
    /// already on that day is corrected, so calling this twice changes the interests and adds nothing.
    /// </summary>
    protected async Task SetInterestsAsync(Completion completion, decimal? working, decimal? netOil, decimal? netGas, DateOnly? from = null)
    {
        var completions = GetRequiredService<IRepository<Completion, Guid>>();
        var stored = await completions.GetAsync(completion.Id);
        var day = from ?? stored.Assignments.Min(x => x.EffectiveDate);
        var values = new WellheadDynamics.WellStrap.Production.Interests(working, netOil, netGas);
        var today = GetRequiredService<WellheadDynamics.WellStrap.Timing.TenantClock>().Today;
        if (stored.Interests.FirstOrDefault(x => x.EffectiveDate == day) is { } entry)
        {
            stored.CorrectInterest(entry.Id, day, values, null, today);
        }
        else
        {
            stored.RecordInterest(Guid.NewGuid(), day, values, null, today);
        }

        await completions.UpdateAsync(stored, autoSave: true);
    }
}
