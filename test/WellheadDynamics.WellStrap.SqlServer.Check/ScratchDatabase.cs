using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using WellheadDynamics.WellStrap.EntityFrameworkCore;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// The database the check makes for itself, uses and drops. Creating, migrating and dropping all go
/// through the database library; this class writes no SQL of its own. It will only drop a database
/// that it saw was not there and then created.
/// </summary>
public sealed class ScratchDatabase : IDisposable
{
    /// <summary>The migration whose data move the check is there to prove. The check loads old-shape data just before it.</summary>
    public const string StopBefore = "DatedInterests";

    private readonly WellStrapDbContext _context;
    private bool _wasAbsent;

    public ScratchDatabase(Action<DbContextOptionsBuilder<WellStrapDbContext>> provider)
    {
        WellStrapEfCoreEntityExtensionMappings.Configure();
        var options = new DbContextOptionsBuilder<WellStrapDbContext>();
        provider(options);
        _context = new WellStrapDbContext(options.Options);
    }

    public static ScratchDatabase OnSqlServer(string connectionString) => new(o => o.UseSqlServer(connectionString));

    /// <summary>The full name of the migration just before the one whose name ends with <paramref name="name"/>.</summary>
    public static string Before(IEnumerable<string> all, string name)
    {
        var ordered = all.ToList();
        var at = ordered.FindIndex(m => m.EndsWith("_" + name, StringComparison.Ordinal));
        if (at < 0)
        {
            throw new InvalidOperationException($"The product has no migration named {name}, so the check cannot stop before it.");
        }

        if (at == 0)
        {
            throw new InvalidOperationException($"{name} is the first migration, so there is nothing to stop at before it.");
        }

        return ordered[at - 1];
    }

    /// <summary>Every migration the product has, oldest first.</summary>
    public IReadOnlyList<string> Migrations() => _context.Database.GetMigrations().ToList();

    public async Task<IReadOnlyList<string>> AppliedAsync() => (await _context.Database.GetAppliedMigrationsAsync()).ToList();

    public async Task<bool> ExistsAsync()
    {
        var exists = await _context.GetService<IRelationalDatabaseCreator>().ExistsAsync();
        if (!exists)
        {
            _wasAbsent = true;
        }

        return exists;
    }

    /// <summary>Applies migrations up to and including the named one, or all of them when none is named. The first creates the database.</summary>
    public async Task MigrateToAsync(string? migration)
    {
        if (!_wasAbsent)
        {
            throw new InvalidOperationException("The check migrates only a database it saw was not there. Ask whether it exists first.");
        }

        await _context.GetService<IMigrator>().MigrateAsync(migration);
    }

    public bool HasPendingModelChanges() => _context.Database.HasPendingModelChanges();

    public string? ServerVersion()
    {
        var connection = _context.Database.GetDbConnection();
        var wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
        {
            connection.Open();
        }

        try
        {
            return connection.ServerVersion;
        }
        finally
        {
            if (wasClosed)
            {
                connection.Close();
            }
        }
    }

    public async Task DropAsync()
    {
        if (!_wasAbsent)
        {
            throw new InvalidOperationException("The check did not create this database, so it will not drop it.");
        }

        await _context.GetService<IRelationalDatabaseCreator>().DeleteAsync();
    }

    public void Dispose() => _context.Dispose();
}
