using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// What the check was told through the environment: where SQL Server is, or that it should run only
/// the parts that need none, and how large a tenant to build.
/// </summary>
public record CheckSettings(string? ConnectionString, bool OnSqlite, int Wells, string? SizeNote)
{
    /// <summary>The owner sets this to a connection string for a database that does not exist yet.</summary>
    public const string ConnectionVariable = "WELLSTRAP_SQLSERVER_CHECK";

    /// <summary>Set to 1 to run the parts that need no SQL Server on the test database. For whoever builds the check.</summary>
    public const string SqliteVariable = "WELLSTRAP_CHECK_ON_SQLITE";

    /// <summary>How many wells the large tenant has. Optional.</summary>
    public const string WellsVariable = "WELLSTRAP_CHECK_WELLS";

    public const int DefaultWells = 30_000;

    /// <summary>Fewer wells than this cannot hold the forty on a route and the twenty-five on a lease with room to spare.</summary>
    public const int FewestWells = 200;

    private static readonly string[] DatabaseKeys = { "Database", "Initial Catalog" };

    public bool ShouldRun => ConnectionString != null || OnSqlite;

    /// <summary>The scratch database's name, from the connection string.</summary>
    public string DatabaseName => ConnectionString == null ? "(the test database, not SQL Server)" : NameIn(ConnectionString)!;

    public static CheckSettings Read() => Read(Environment.GetEnvironmentVariable);

    public static CheckSettings Read(Func<string, string?> environment)
    {
        var connection = environment(ConnectionVariable);
        connection = string.IsNullOrWhiteSpace(connection) ? null : connection.Trim();
        if (connection != null && NameIn(connection) == null)
        {
            // The string itself is not repeated: it may hold a password.
            throw new InvalidOperationException(
                $"{ConnectionVariable} must name the scratch database to create, as in \"Database=WellStrapCheck\". It names none.");
        }

        var given = environment(WellsVariable)?.Trim();
        var (wells, note) = (DefaultWells, (string?)null);
        if (!string.IsNullOrEmpty(given))
        {
            if (int.TryParse(given, out var asked) && asked >= FewestWells)
            {
                wells = asked;
            }
            else
            {
                note = $"{WellsVariable} was \"{given}\", which is not a whole number of at least {FewestWells}; {DefaultWells:N0} wells were used.";
            }
        }

        return new CheckSettings(connection, connection == null && environment(SqliteVariable)?.Trim() == "1", wells, note);
    }

    private static string? NameIn(string connectionString)
    {
        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        return DatabaseKeys.Where(parts.ContainsKey).Select(x => parts[x]?.ToString()).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
    }

    /// <summary>
    /// The text with the connection string, and every value in it other than the database's name,
    /// taken out. Error messages from a database driver are apt to repeat where they were connecting.
    /// </summary>
    public static string Hide(string text, string? connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
        {
            return text;
        }

        text = text.Replace(connectionString, "(connection string)", StringComparison.OrdinalIgnoreCase);
        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var values = new List<string>();
        foreach (string key in parts.Keys)
        {
            var value = parts[key]?.ToString();
            if (!DatabaseKeys.Contains(key, StringComparer.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value) && value.Length >= 3
                && !bool.TryParse(value, out _))
            {
                values.Add(value);
            }
        }

        foreach (var value in values.OrderByDescending(x => x.Length))
        {
            text = text.Replace(value, "(hidden)", StringComparison.OrdinalIgnoreCase);
        }

        return text.Replace("Password", "(hidden)", StringComparison.OrdinalIgnoreCase);
    }
}
