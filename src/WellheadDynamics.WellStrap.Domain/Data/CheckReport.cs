using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>
/// The outcome of checking the central database and every dedicated tenant database, without
/// changing any of them. Names only: nothing here says where a database is or how it is opened.
/// </summary>
public class CheckReport
{
    private readonly List<MigrationResult> _results = new();
    private readonly List<string> _backUp = new();

    /// <summary>One line per database, the central one first, then tenants by name.</summary>
    public IReadOnlyList<MigrationResult> Results => _results;

    public bool HasFailures => Note != null || _results.Any(r => !r.Succeeded);

    /// <summary>Set when the check could not get as far as it should, and why. Counts as a failure.</summary>
    public string? Note { get; set; }

    /// <summary>Tenants with no database of their own. Their data is in the central database.</summary>
    public int SharedTenants { get; set; }

    /// <summary>Every database a full backup must hold, whether or not it passed the check.</summary>
    public IReadOnlyList<string> BackUp => _backUp;

    public void Add(MigrationResult result)
    {
        _results.Add(result);
        _backUp.Add(result.Database);
    }
}
