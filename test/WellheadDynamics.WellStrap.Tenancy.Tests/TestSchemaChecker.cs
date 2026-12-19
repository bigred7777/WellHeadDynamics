using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using WellheadDynamics.WellStrap.Data;
using WellheadDynamics.WellStrap.EntityFrameworkCore;

namespace WellheadDynamics.WellStrap.Tenancy;

/// <summary>Schema states a test asks the checker to report, by database file name.</summary>
public class TestCheckFaults
{
    public Dictionary<string, (int Pending, int Unknown)> States { get; } = new();
}

/// <summary>
/// Says whether the current tenant's database exists and has tables. The tests' databases are
/// made from the model, with no migration history, so pending and unknown counts are whatever a
/// test asks for; the real reading of the history is tested in the EF Core tests.
/// </summary>
public class TestSchemaChecker : IWellStrapDbSchemaChecker
{
    private readonly IServiceProvider _serviceProvider;
    private readonly TestCheckFaults _faults;

    public TestSchemaChecker(IServiceProvider serviceProvider, TestCheckFaults faults)
    {
        _serviceProvider = serviceProvider;
        _faults = faults;
    }

    public async Task<SchemaState> CheckAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<WellStrapDbContext>();
        var connectionString = dbContext.Database.GetConnectionString() ?? "";
        var creator = dbContext.GetService<IRelationalDatabaseCreator>();

        if (!await creator.ExistsAsync())
        {
            return new SchemaState(false, false, 0, 0);
        }

        if (!await creator.HasTablesAsync())
        {
            return new SchemaState(true, false, 0, 0);
        }

        foreach (var (name, state) in _faults.States)
        {
            if (connectionString.Contains(name + ".db", StringComparison.OrdinalIgnoreCase))
            {
                return new SchemaState(true, true, state.Pending, state.Unknown);
            }
        }

        return new SchemaState(true, true, 0, 0);
    }
}
