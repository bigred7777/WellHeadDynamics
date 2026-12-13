using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// How many times SQL Server has searched and scanned each index on the completion history. Read
/// before and after a piece of work, the difference is what that work did. SQL Server only: the
/// counts come from its own usage view, which the login must be allowed to read.
/// </summary>
public static class IndexUse
{
    public sealed record Row(string Name, long Seeks, long Scans);

    // A fixed statement with nothing put into it.
    private const string Sql = """
        SELECT i.name AS Name, COALESCE(u.user_seeks, 0) AS Seeks, COALESCE(u.user_scans, 0) AS Scans
        FROM sys.indexes i
        LEFT JOIN sys.dm_db_index_usage_stats u
            ON u.object_id = i.object_id AND u.index_id = i.index_id AND u.database_id = DB_ID()
        WHERE i.object_id = OBJECT_ID('WsCompletionAssignments') AND i.name IS NOT NULL
        """;

    public static async Task<IReadOnlyList<Row>> ReadAsync(DbContext db) =>
        await db.Database.SqlQueryRaw<Row>(Sql).ToListAsync();

    /// <summary>What happened between two readings, index by index, in name order.</summary>
    public static IReadOnlyList<Row> Between(IReadOnlyList<Row> before, IReadOnlyList<Row> after) =>
        after.OrderBy(x => x.Name, System.StringComparer.Ordinal)
            .Select(a =>
            {
                var b = before.FirstOrDefault(x => x.Name == a.Name);
                return new Row(a.Name, a.Seeks - (b?.Seeks ?? 0), a.Scans - (b?.Scans ?? 0));
            })
            .ToList();
}
