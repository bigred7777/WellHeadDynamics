using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// Puts interests into the three columns a completion had before dated interests, and reads them
/// back, on a database that is still in that shape. SQL Server only. The statements are fixed; only
/// values are put in, as parameters.
/// </summary>
public static class OldShape
{
    /// <summary>A value for one of the old columns, sent as the column's own type, decimal(9,8).</summary>
    public static SqlParameter Interest(string name, decimal? value) =>
        new(name, SqlDbType.Decimal) { Precision = 9, Scale = 8, Value = (object?)value ?? DBNull.Value };

    public static Task SetAsync(DbContext db, Guid completionId, decimal? working, decimal? netOil, decimal? netGas) =>
        db.Database.ExecuteSqlRawAsync(
            "UPDATE WsCompletions SET WorkingInterest = @working, NetOilInterest = @netOil, NetGasInterest = @netGas WHERE Id = @id",
            Interest("@working", working), Interest("@netOil", netOil), Interest("@netGas", netGas),
            new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = completionId });

    public sealed record Stored(decimal? WorkingInterest, decimal? NetOilInterest, decimal? NetGasInterest);

    /// <summary>What the three old columns hold for a completion, so the check can see its own data went in as meant.</summary>
    public static async Task<Stored> ReadAsync(DbContext db, Guid completionId) =>
        (await db.Database
            .SqlQueryRaw<Stored>(
                "SELECT WorkingInterest, NetOilInterest, NetGasInterest FROM WsCompletions WHERE Id = @id",
                new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = completionId })
            .ToListAsync()).Single();
}
