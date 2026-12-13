namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>
/// Which database the tenancy test harness runs on. It is SQLite files, made and removed by the
/// harness, unless a test assembly sets a SQL Server connection string here before its first test.
/// Only the SQL Server check does, and it is an assembly of its own, so no other test ever sees
/// this set.
/// </summary>
public static class TestDatabaseMode
{
    /// <summary>
    /// When set, the harness uses this database for everything, host side only, and creates no
    /// tables: the schema is whatever the migrations already applied to it have made.
    /// </summary>
    public static string? SqlServerConnectionString { get; set; }
}
