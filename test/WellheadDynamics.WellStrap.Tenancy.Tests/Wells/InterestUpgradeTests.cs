using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using WellheadDynamics.WellStrap.EntityFrameworkCore;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells;

/// <summary>
/// The upgrade to dated interests. The database is put back into its old shape, with the three
/// interest columns on the completion, and the statement the migration runs is run against it.
/// Only the database's own expression for a new id differs from what SQL Server is given.
/// </summary>
public class InterestUpgradeTests : NetTestBase
{
    /// <summary>A new id written the way this database keeps ids.</summary>
    private const string NewId =
        "upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-8' || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6)))";

    private async Task<WellStrapDbContext> OldShapeAsync()
    {
        var db = await GetRequiredService<IDbContextProvider<WellStrapDbContext>>().GetDbContextAsync();
        await db.SaveChangesAsync();
        foreach (var column in new[] { "WorkingInterest", "NetOilInterest", "NetGasInterest" })
        {
            await db.Database.ExecuteSqlRawAsync($"ALTER TABLE WsCompletions ADD COLUMN {column} TEXT NULL");
        }

        await db.Database.ExecuteSqlRawAsync("DELETE FROM WsCompletionInterests");
        return db;
    }

    private static Task OldInterestsAsync(WellStrapDbContext db, Guid completionId, string working, string netOil, string netGas) =>
        db.Database.ExecuteSqlRawAsync(
            $"UPDATE WsCompletions SET WorkingInterest = {working}, NetOilInterest = {netOil}, NetGasInterest = {netGas} WHERE Id = '{completionId.ToString().ToUpperInvariant()}'");

    [Fact]
    public async Task The_first_entry_carries_the_old_interests_from_the_completions_first_day_and_net_reads_as_before()
    {
        var tenant = await NewTenantAsync("upgrade");
        Site s = null!;
        decimal? netBefore = null;
        await InTenantAsync(tenant, async () =>
        {
            // Well 1 has 100% and 82.5%; well 2 has none. A third has only a working interest.
            s = await SeedAsync();
            netBefore = (await Production.GetForWellAsync(s.One.Id)).Months.Single(x => x.Month == Month).NetOil;
            netBefore.ShouldBe(22.28m);
        });

        Guid third = default;
        await InTenantAsync(tenant, async () =>
        {
            var (_, c3) = await AddWellAsync(s.B, "3");
            third = c3.Id;
            var db = await OldShapeAsync();
            await OldInterestsAsync(db, s.C1.Id, "'1.0'", "'0.825'", "'0.825'");
            await OldInterestsAsync(db, third, "'0.5'", "NULL", "NULL");

            await db.Database.ExecuteSqlRawAsync(InterestUpgradeSql.Move(NewId));
        });

        await InTenantAsync(tenant, async () =>
        {
            var entries = await GetRequiredService<IRepository<CompletionInterest, Guid>>().GetListAsync();
            entries.Count.ShouldBe(2);
            entries.Select(x => x.Id).Distinct().Count().ShouldBe(2);

            var first = entries.Single(x => x.CompletionId == s.C1.Id);
            var completion = await CompletionAsync(s.C1.Id);
            // Dated the completion's first record, which is before its first allocated day.
            first.EffectiveDate.ShouldBe(completion.Assignments.Min(x => x.EffectiveDate));
            first.ToInterests().ShouldBe(new Interests(1m, 0.825m, 0.825m));
            (first.TenantId, first.Comments).ShouldBe((tenant, null));

            entries.Single(x => x.CompletionId == third).ToInterests().ShouldBe(new Interests(0.5m, null, null));
            entries.ShouldNotContain(x => x.CompletionId == s.C2.Id);

            // What the well's month showed before the upgrade, it shows after.
            var month = (await Production.GetForWellAsync(s.One.Id)).Months.Single(x => x.Month == Month);
            month.NetOil.ShouldBe(netBefore);
            (await Production.GetForWellAsync(s.Two.Id)).Months.Single(x => x.Month == Month).NetOil.ShouldBeNull();
        });
    }

    [Fact]
    public async Task A_completion_allocated_before_its_first_record_keeps_those_days_net()
    {
        var tenant = await NewTenantAsync("upgrade-early");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var db = await OldShapeAsync();
            await OldInterestsAsync(db, s.C1.Id, "'1.0'", "'0.825'", "'0.825'");
            // Odd data: the completion's records all start after a day it was allocated on.
            var firstDay = (await GetRequiredService<IRepository<WellDailyAllocation>>().GetListAsync(x => x.CompletionId == s.C1.Id)).Min(x => x.Date);
            await db.Database.ExecuteSqlRawAsync(
                $"UPDATE WsCompletionAssignments SET EffectiveDate = '{firstDay.AddDays(1):yyyy-MM-dd}' WHERE CompletionId = '{s.C1.Id.ToString().ToUpperInvariant()}' AND EffectiveDate < '{firstDay:yyyy-MM-dd}'");

            await db.Database.ExecuteSqlRawAsync(InterestUpgradeSql.Move(NewId));

            var entry = (await GetRequiredService<IRepository<CompletionInterest, Guid>>().GetListAsync()).Single();
            entry.EffectiveDate.ShouldBe(firstDay);
        });
    }
}
