using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

public class ScratchDatabaseTests
{
    [Fact]
    public void Picks_the_migration_before_a_named_one()
    {
        var all = new[] { "20260101000000_First", "20260201000000_Second", "20260301000000_DatedInterests", "20260401000000_Later" };
        ScratchDatabase.Before(all, "DatedInterests").ShouldBe("20260201000000_Second");
    }

    [Fact]
    public void Says_so_plainly_when_the_named_migration_is_not_there_or_is_the_first()
    {
        Should.Throw<InvalidOperationException>(() => ScratchDatabase.Before(new[] { "20260101000000_First" }, "DatedInterests"))
            .Message.ShouldContain("DatedInterests");
        Should.Throw<InvalidOperationException>(() => ScratchDatabase.Before(new[] { "20260101000000_DatedInterests" }, "DatedInterests"))
            .Message.ShouldContain("first");
    }

    [Fact]
    public void The_product_has_the_migration_the_check_stops_before()
    {
        using var scratch = new ScratchDatabase(o => o.UseSqlite("Data Source=:memory:"));
        ScratchDatabase.Before(scratch.Migrations(), ScratchDatabase.StopBefore).ShouldEndWith("_AddStatusOnlyMaySet");
    }

    /// <summary>
    /// The refusal, on a file database standing in for one that is already there. The product's
    /// migrations are written for SQL Server and cannot be applied to a file database, so creating
    /// and migrating are not rehearsed here; the owner's run is their first run.
    /// </summary>
    [Fact]
    public async Task A_database_that_is_already_there_is_neither_migrated_nor_dropped()
    {
        var file = Path.Combine(Path.GetTempPath(), $"scratch-{Guid.NewGuid():N}.db");
        try
        {
            using (var absent = OnFile(file))
            {
                (await absent.ExistsAsync()).ShouldBeFalse();
            }

            await File.WriteAllTextAsync(file, "someone else's");
            using var there = OnFile(file);
            (await Should.ThrowAsync<InvalidOperationException>(() => there.DropAsync())).Message.ShouldContain("did not create");
            (await there.ExistsAsync()).ShouldBeTrue();
            (await Should.ThrowAsync<InvalidOperationException>(() => there.MigrateToAsync(null))).Message.ShouldContain("was not there");
            (await Should.ThrowAsync<InvalidOperationException>(() => there.DropAsync())).Message.ShouldContain("did not create");
            (await File.ReadAllTextAsync(file)).ShouldBe("someone else's");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }

    private static ScratchDatabase OnFile(string file)
    {
        return new ScratchDatabase(o => o.UseSqlite($"Data Source={file}"));
    }
}
