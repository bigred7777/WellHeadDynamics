using System;
using System.Collections.Generic;
using System.Linq;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>
/// Counts the rows the database hands back while a piece of a test runs. A test of how much work a
/// query does counts rows, which do not vary from run to run, and not seconds, which do.
/// The count is of reads asked of the database, so a command read to its end counts its rows and one more.
/// </summary>
public sealed class RowsRead : DbCommandInterceptor
{
    private sealed class Tally
    {
        public long Rows;
        public readonly List<RecordedCommand> Commands = new();
    }

    /// <summary>A command that read from the database: its text, and its parameters by name.</summary>
    public sealed record RecordedCommand(string Text, IReadOnlyDictionary<string, object?> Parameters);

    private static readonly AsyncLocal<Tally?> Current = new();

    /// <summary>Runs the action and returns how many reads every command inside it made: its rows, and one for finding the end.</summary>
    public static async Task<long> Count(Func<Task> action)
    {
        var before = Current.Value;
        var tally = new Tally();
        Current.Value = tally;
        try
        {
            await action();
            return Interlocked.Read(ref tally.Rows);
        }
        finally
        {
            Current.Value = before;
        }
    }

    /// <summary>Runs the action and returns every command inside it that read from the database, in the order they finished.</summary>
    public static async Task<IReadOnlyList<RecordedCommand>> Commands(Func<Task> action)
    {
        var before = Current.Value;
        var tally = new Tally();
        Current.Value = tally;
        try
        {
            await action();
            lock (tally.Commands)
            {
                return tally.Commands.ToList();
            }
        }
        finally
        {
            Current.Value = before;
        }
    }

    public override InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result)
    {
        var tally = Current.Value;
        if (tally != null)
        {
            Interlocked.Add(ref tally.Rows, eventData.ReadCount);
            lock (tally.Commands)
            {
                tally.Commands.Add(new RecordedCommand(
                    command.CommandText, command.Parameters.Cast<DbParameter>().ToDictionary(x => x.ParameterName, x => x.Value)));
            }
        }

        return result;
    }
}
