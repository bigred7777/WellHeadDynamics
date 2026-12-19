using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.EntityFrameworkCore;

/// <summary>
/// Reading a database's state for the check run after a restore. Each test has its own SQLite
/// file; the schema changes listed are the real ones, which is all the reading needs of them.
/// </summary>
public class SchemaCheckerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wellstrap-check-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_folder, "one.db");

    public SchemaCheckerTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }

    private WellStrapDbContext Context() =>
        new(new DbContextOptionsBuilder<WellStrapDbContext>().UseSqlite($"Data Source={File_}").Options);

    private async Task CreateTablesAsync()
    {
        await using var context = Context();
        await context.GetService<IRelationalDatabaseCreator>().CreateAsync();
        await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
    }

    private async Task RecordAsync(params string[] migrations)
    {
        await using var connection = new SqliteConnection($"Data Source={File_}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL);";
        await command.ExecuteNonQueryAsync();
        foreach (var migration in migrations)
        {
            command.CommandText = $"INSERT INTO \"__EFMigrationsHistory\" VALUES ('{migration}', '11.0.0');";
            await command.ExecuteNonQueryAsync();
        }
    }

    private async Task<Data.SchemaState> StateAsync()
    {
        await using var context = Context();
        return await EntityFrameworkCoreWellStrapDbSchemaChecker.StateOfAsync(context);
    }

    private string[] Known()
    {
        using var context = Context();
        return context.Database.GetMigrations().ToArray();
    }

    [Fact]
    public async Task A_database_that_is_not_there_is_reported_and_not_made()
    {
        var state = await StateAsync();

        state.Exists.ShouldBeFalse();
        File.Exists(File_).ShouldBeFalse();
    }

    [Fact]
    public async Task An_empty_database_has_no_tables()
    {
        File.WriteAllBytes(File_, Array.Empty<byte>());

        var state = await StateAsync();

        state.Exists.ShouldBeTrue();
        state.HasTables.ShouldBeFalse();
    }

    [Fact]
    public async Task With_no_history_every_change_is_pending()
    {
        await CreateTablesAsync();

        var state = await StateAsync();

        Known().Length.ShouldBeGreaterThan(0);
        state.ShouldBe(new Data.SchemaState(true, true, Known().Length, 0));
    }

    [Fact]
    public async Task With_every_change_recorded_nothing_is_pending()
    {
        await CreateTablesAsync();
        await RecordAsync(Known());

        (await StateAsync()).ShouldBe(new Data.SchemaState(true, true, 0, 0));
    }

    [Fact]
    public async Task One_change_short_is_one_pending()
    {
        await CreateTablesAsync();
        await RecordAsync(Known().SkipLast(1).ToArray());

        (await StateAsync()).ShouldBe(new Data.SchemaState(true, true, 1, 0));
    }

    [Fact]
    public async Task A_change_this_version_does_not_know_is_counted()
    {
        await CreateTablesAsync();
        await RecordAsync(Known().Append("99991231000000_FromLater").ToArray());

        (await StateAsync()).ShouldBe(new Data.SchemaState(true, true, 0, 1));
    }

    [Fact]
    public async Task Looking_changes_nothing()
    {
        await CreateTablesAsync();
        await RecordAsync(Known());
        SqliteConnection.ClearAllPools();
        var before = File.ReadAllBytes(File_);

        await StateAsync();

        SqliteConnection.ClearAllPools();
        File.ReadAllBytes(File_).SequenceEqual(before).ShouldBeTrue();
    }
}
