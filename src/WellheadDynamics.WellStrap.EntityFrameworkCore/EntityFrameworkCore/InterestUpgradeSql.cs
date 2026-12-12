namespace WellheadDynamics.WellStrap.EntityFrameworkCore;

/// <summary>
/// The one statement that carries completions' interests from the three columns they used to be in
/// to their dated history. It is kept apart from the migration that runs it so that a test can run
/// the same statement against a database in the old shape.
/// </summary>
public static class InterestUpgradeSql
{
    /// <summary>
    /// Gives every completion that has an interest its first entry, with those interests, dated the
    /// earliest day the completion has a record or an allocation for, so that no day that had a net
    /// figure loses it. <paramref name="newId"/> is the database's expression for a new id.
    /// </summary>
    public static string Move(string newId) => $"""
        INSERT INTO WsCompletionInterests (Id, TenantId, CompletionId, EffectiveDate, Working, NetOil, NetGas, CreationTime)
        SELECT {newId}, c.TenantId, c.Id, f.FirstDay, c.WorkingInterest, c.NetOilInterest, c.NetGasInterest, c.CreationTime
        FROM WsCompletions c
        JOIN (
            SELECT d.CompletionId, MIN(d.Day) AS FirstDay
            FROM (
                SELECT a.CompletionId, a.EffectiveDate AS Day FROM WsCompletionAssignments a
                UNION ALL
                SELECT w.CompletionId, w.Date AS Day FROM WsWellDailyAllocations w
            ) d
            GROUP BY d.CompletionId
        ) f ON f.CompletionId = c.Id
        WHERE c.WorkingInterest IS NOT NULL OR c.NetOilInterest IS NOT NULL OR c.NetGasInterest IS NOT NULL
        """;

    /// <summary>The way back: each completion's latest entry into the three columns.</summary>
    public const string MoveBack = """
        UPDATE WsCompletions
        SET WorkingInterest = (SELECT i.Working FROM WsCompletionInterests i WHERE i.CompletionId = WsCompletions.Id
                AND i.EffectiveDate = (SELECT MAX(l.EffectiveDate) FROM WsCompletionInterests l WHERE l.CompletionId = WsCompletions.Id)),
            NetOilInterest = (SELECT i.NetOil FROM WsCompletionInterests i WHERE i.CompletionId = WsCompletions.Id
                AND i.EffectiveDate = (SELECT MAX(l.EffectiveDate) FROM WsCompletionInterests l WHERE l.CompletionId = WsCompletions.Id)),
            NetGasInterest = (SELECT i.NetGas FROM WsCompletionInterests i WHERE i.CompletionId = WsCompletions.Id
                AND i.EffectiveDate = (SELECT MAX(l.EffectiveDate) FROM WsCompletionInterests l WHERE l.CompletionId = WsCompletions.Id))
        """;
}
