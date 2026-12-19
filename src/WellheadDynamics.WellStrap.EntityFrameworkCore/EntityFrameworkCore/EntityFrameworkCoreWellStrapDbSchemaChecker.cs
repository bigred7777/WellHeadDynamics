using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;
using WellheadDynamics.WellStrap.Data;

namespace WellheadDynamics.WellStrap.EntityFrameworkCore;

/// <summary>
/// Reads the state of the database the current tenant resolves to, for the check run after a
/// restore. It asks whether the database exists before anything else, because opening a
/// connection can create a missing database on some providers. It writes nothing.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IWellStrapDbSchemaChecker))]
public class EntityFrameworkCoreWellStrapDbSchemaChecker : IWellStrapDbSchemaChecker, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public EntityFrameworkCoreWellStrapDbSchemaChecker(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public Task<SchemaState> CheckAsync()
    {
        // Resolved here, not injected, so the connection string is the current tenant's.
        return StateOfAsync(_serviceProvider.GetRequiredService<WellStrapDbContext>());
    }

    public static async Task<SchemaState> StateOfAsync(DbContext context)
    {
        var creator = context.GetService<IRelationalDatabaseCreator>();

        if (!await creator.ExistsAsync())
        {
            return new SchemaState(false, false, 0, 0);
        }

        if (!await creator.HasTablesAsync())
        {
            return new SchemaState(true, false, 0, 0);
        }

        var known = context.Database.GetMigrations().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new SchemaState(true, true, known.Count(k => !applied.Contains(k)), applied.Count(a => !known.Contains(a)));
    }
}
