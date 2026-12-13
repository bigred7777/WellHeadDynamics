using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WellheadDynamics.WellStrap.EntityFrameworkCore;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Reports.Wells;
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
        var steps = _fixture.Steps;
        var scratch = _fixture.Scratch;

        // The check works as a tenant on the shared database, by id alone. No tenant is created: the
        // records only need a tenant id to belong to, and its pick lists.
        using (CurrentTenant.Change(Guid.NewGuid()))
        {
            Basics? basics = null;
            if (scratch != null)
            {
                basics = await UpgradeAsync(steps, scratch);
            }

            LargeTenantFacts? facts = null;
            await steps.RunAsync("Large tenant", async () =>
            {
                facts = await BuildLargeTenantAsync(Settings.Wells, basics);
                return $"{facts.Wells:N0} wells, {facts.Wells * 3:N0} history rows";
            });

            var users = new List<(Guid User, int Sees)>();
            await steps.RunAsync("Measure", async () =>
            {
                users.Add(await MeasureAsync("A route of 40 wells", (AccessKind.Route, facts!.RouteId), facts.OnRoute));
                users.Add(await MeasureAsync("Nearly every well", (AccessKind.Lease, facts.LeaseOfMostId), facts.OnLeaseOfMost));
                return null;
            });

            if (scratch != null)
            {
                await steps.RunAsync("Indexes", () => IndexesAsync(users), laterStepsNeedIt: false);
            }
        }

        var path = _fixture.WriteResult();
        Result.AllPassed.ShouldBeTrue($"The check did not pass. What it found is in {path}");
    }

    /// <summary>Old-shape data, the migration that moves it, and whether it arrived. SQL Server only.</summary>
    private async Task<Basics?> UpgradeAsync(StepRunner steps, ScratchDatabase scratch)
    {
        Basics? basics = null;
        var firstDay = new DateOnly(2024, 3, 1);
        var old = new (string Number, decimal? Working, decimal? NetOil, decimal? NetGas)[]
        {
            ("OLD-1", 1m, 0.825m, 0.8125m), ("OLD-2", 0.5m, null, null), ("OLD-3", null, null, null),
        };
        var ids = new Dictionary<string, Guid>();

        await steps.RunAsync("Old-shape data", async () =>
        {
            await WithUnitOfWorkAsync(() => GetRequiredService<DefaultListsDataSeedContributor>().SeedAsync(new DataSeedContext(CurrentTenant.Id)));
            await WithUnitOfWorkAsync(async () =>
            {
                var b = basics = await SeedBasicsAsync();
                var db = await GetRequiredService<IDbContextProvider<WellStrapDbContext>>().GetDbContextAsync();
                foreach (var (number, working, netOil, netGas) in old)
                {
                    var id = await InsertBareCompletionAsync(b, number, firstDay);
                    ids[number] = id;
                    await OldShape.SetAsync(db, id, working, netOil, netGas);
                    (await OldShape.ReadAsync(db, id)).ShouldBe(
                        new OldShape.Stored(working, netOil, netGas), $"{number}: the old columns should hold what the check put in");
                }
            });
            return "three completions: all three interests, one, none";
        });

        await steps.RunAsync("Migrate to the end", async () =>
        {
            await scratch.MigrateToAsync(null);
            return (await scratch.AppliedAsync()).Last();
        });

        await steps.RunAsync("Check the move", async () =>
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var wanted = ids.Values.ToList();
                var entries = await GetRequiredService<IRepository<CompletionInterest, Guid>>().GetListAsync(x => wanted.Contains(x.CompletionId));
                entries.Count.ShouldBe(2, "the two completions that had an interest should each have one entry, and the third none");
                entries.Select(x => x.Id).Distinct().Count().ShouldBe(2);
                entries.ShouldAllBe(x => x.Id != Guid.Empty);
                foreach (var (number, working, netOil, netGas) in old.Take(2))
                {
                    var entry = entries.Single(x => x.CompletionId == ids[number]);
                    entry.ToInterests().ShouldBe(new Interests(working, netOil, netGas), number);
                    entry.EffectiveDate.ShouldBe(firstDay, $"{number} should be dated the completion's first record");
                }
            });
            scratch.HasPendingModelChanges().ShouldBeFalse("the model should have no changes waiting for a migration");
            return "two entries with the old values, dated the first record; none for the completion that had none; no pending model changes";
        });

        return basics;
    }

    /// <summary>Asks for both users' scopes once more, between two readings of SQL Server's index counts.</summary>
    private async Task<string?> IndexesAsync(IReadOnlyList<(Guid User, int Sees)> users)
    {
        IReadOnlyList<IndexUse.Row> before = null!;
        IReadOnlyList<IndexUse.Row> after = null!;
        await WithUnitOfWorkAsync(async () => before = await IndexUse.ReadAsync(await GetRequiredService<IDbContextProvider<WellStrapDbContext>>().GetDbContextAsync()));
        foreach (var (user, _) in users)
        {
            await WithUnitOfWorkAsync(() => AsUserAsync(user, () => Scope.VisibleWellIdsAsync()));
        }

        await WithUnitOfWorkAsync(async () => after = await IndexUse.ReadAsync(await GetRequiredService<IDbContextProvider<WellStrapDbContext>>().GetDbContextAsync()));
        foreach (var row in IndexUse.Between(before, after))
        {
            Result.Index(row.Name, row.Seeks, row.Scans);
        }

        return "counted while each user's scope was asked for once";
    }

    /// <summary>The scope, the scope asked again, the first page of the well list and the well list report, as one limited user.</summary>
    private async Task<(Guid User, int Sees)> MeasureAsync(string who, (AccessKind Kind, Guid Id) limit, int sees)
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

        // The same report in its two parts, so a slow one shows which part is slow.
        ReportWorld world = null!;
        await WithUnitOfWorkAsync(() => AsUserAsync(user, async () =>
        {
            world = await Measurements.TakeAsync(Result, $"{who}: the report, reading", async () =>
            {
                var read = GetRequiredService<ReportWorld>();
                await read.LoadAsync(await Scope.VisibleWellIdsAsync(), await Scope.VisibleBatteryIdsAsync());
                return read;
            });
            var rows = await Measurements.TakeAsync(Result, $"{who}: the report, building rows", () =>
                new WellListReport().RunAsync(new ReportContext(world, new RunReportDto { Key = "well-list" }, default, default, DateOnly.FromDateTime(DateTime.UtcNow), null)));
            rows.Count.ShouldBe(sees);
        }));

        return (user, sees);
    }
}
