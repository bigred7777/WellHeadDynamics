using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Tenancy.Access;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// The check itself: one run, in order, that writes down what it found. On SQL Server it proves the
/// migrations and measures the large-tenant case; told to run on the test database it does only the
/// parts that need no SQL Server. See "Checking on SQL Server" in docs/operations/first-run.md.
/// </summary>
public class TheCheck : LargeTenantTestBase, IClassFixture<CheckFixture>
{
    private readonly CheckFixture _fixture;

    public TheCheck(CheckFixture fixture)
    {
        _fixture = fixture;
    }

    private CheckSettings Settings => _fixture.Settings;

    private CheckResult Result => _fixture.Result;

    [SqlServerFact]
    public async Task The_whole_check()
    {
        var steps = new StepRunner(Result);
        if (_fixture.StoppedEarly)
        {
            steps.Stop();
        }

        // The check works as a tenant on the shared database, by id alone. No tenant is created: the
        // records only need a tenant id to belong to, and its pick lists.
        using (CurrentTenant.Change(Guid.NewGuid()))
        {
            LargeTenantFacts? facts = null;
            await steps.RunAsync("Large tenant", async () =>
            {
                await WithUnitOfWorkAsync(() => GetRequiredService<WellheadDynamics.WellStrap.Lists.DefaultListsDataSeedContributor>()
                    .SeedAsync(new Volo.Abp.Data.DataSeedContext(CurrentTenant.Id)));
                facts = await BuildLargeTenantAsync(Settings.Wells);
                return $"{facts.Wells:N0} wells, {facts.Wells * 3:N0} history rows";
            });
            await steps.RunAsync("Measure", async () =>
            {
                await MeasureAsync("A route of 40 wells", facts!, (AccessKind.Route, facts!.RouteId), facts.OnRoute);
                await MeasureAsync("Nearly every well", facts, (AccessKind.Lease, facts.LeaseOfMostId), facts.OnLeaseOfMost);
                return null;
            });
        }

        var path = Result.Write(AppContext.BaseDirectory, Settings, null, DateTime.Now);
        Result.AllPassed.ShouldBeTrue($"The check did not pass. What it found is in {path}");
    }

    /// <summary>The scope, the scope asked again, the first page of the well list and the well list report, as one limited user.</summary>
    private async Task MeasureAsync(string who, LargeTenantFacts facts, (AccessKind Kind, Guid Id) limit, int sees)
    {
        var user = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => LimitAsync(user, limit));

        await WithUnitOfWorkAsync(() => AsUserAsync(user, async () =>
        {
            var wells = await Measurements.TakeAsync(Result, $"{who}: the scope", () => Scope.VisibleWellIdsAsync());
            wells!.Count.ShouldBe(sees, $"{who} should see {sees:N0} wells");
            await Measurements.TakeAsync(Result, $"{who}: the scope, asked again", () => Scope.VisibleWellIdsAsync());
        }));

        await WithUnitOfWorkAsync(() => AsUserAsync(user, async () =>
        {
            var page = await Measurements.TakeAsync(Result, $"{who}: the well list, first page", () => GetRequiredService<IWellsAppService>().GetListAsync(new WellListInput()));
            page.TotalCount.ShouldBe(sees);
        }));

        await WithUnitOfWorkAsync(() => AsUserAsync(user, async () =>
        {
            var report = await Measurements.TakeAsync(
                Result, $"{who}: the well list report", () => GetRequiredService<IReportsAppService>().RunAsync(new RunReportDto { Key = "well-list" }));
            report.RowCount.ShouldBe(sees);
        }));
    }
}
