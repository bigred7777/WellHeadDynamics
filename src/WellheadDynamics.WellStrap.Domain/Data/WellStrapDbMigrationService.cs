using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.MultiTenancy;
using WellheadDynamics.WellStrap.Settings;
using Volo.Abp.TenantManagement;
using WellheadDynamics.WellStrap.Tenants;

namespace WellheadDynamics.WellStrap.Data;

public class WellStrapDbMigrationService : ITransientDependency
{
    public ILogger<WellStrapDbMigrationService> Logger { get; set; }

    private readonly IConfiguration _configuration;
    private readonly IDataSeeder _dataSeeder;
    private readonly IEnumerable<IWellStrapDbSchemaMigrator> _dbSchemaMigrators;
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;

    public WellStrapDbMigrationService(
        IDataSeeder dataSeeder,
        ITenantRepository tenantRepository,
        ICurrentTenant currentTenant,
        IEnumerable<IWellStrapDbSchemaMigrator> dbSchemaMigrators,
        IConfiguration configuration)
    {
        _configuration = configuration;
        _dataSeeder = dataSeeder;
        _tenantRepository = tenantRepository;
        _currentTenant = currentTenant;
        _dbSchemaMigrators = dbSchemaMigrators;

        Logger = NullLogger<WellStrapDbMigrationService>.Instance;
    }

    /// <summary>
    /// The upgrade command's entry point. Creates the first migration if the
    /// project has none yet, otherwise upgrades every database.
    /// </summary>
    public async Task<MigrationReport> MigrateAsync()
    {
        var initialMigrationAdded = AddInitialMigrationIfNotExist();

        if (initialMigrationAdded)
        {
            return new MigrationReport();
        }

        return await MigrateDatabasesAsync();
    }

    /// <summary>
    /// Upgrades the central database, then each dedicated tenant database.
    /// A failure in the central database stops the run. A failure in one
    /// tenant's database is recorded and the run continues with the next.
    /// </summary>
    public async Task<MigrationReport> MigrateDatabasesAsync()
    {
        var report = new MigrationReport();

        Logger.LogInformation("Started database migrations...");

        try
        {
            await MigrateDatabaseSchemaAsync();
            await SeedDataAsync();
            report.Add(new MigrationResult(MigrationReport.HostDatabaseName, true, null));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "The host database migration failed. Tenant databases were not touched.");
            report.Add(new MigrationResult(MigrationReport.HostDatabaseName, false, Describe(ex)));
            return report;
        }

        Logger.LogInformation("Successfully completed host database migrations.");

        if (!MultiTenancyConsts.IsEnabled)
        {
            return report;
        }

        var tenants = await _tenantRepository.GetListAsync(includeDetails: true);

        var migratedDatabaseSchemas = new HashSet<string>();
        foreach (var tenant in tenants.OrderBy(t => t.Name))
        {
            // Only a tenant with its own connection string has its own database to report on.
            var hasOwnDatabase = tenant.ConnectionStrings.Any();

            try
            {
                using (_currentTenant.Change(tenant.Id))
                {
                    if (hasOwnDatabase)
                    {
                        var tenantConnectionStrings = tenant.ConnectionStrings
                            .Select(x => x.Value)
                            .ToList();

                        if (!migratedDatabaseSchemas.IsSupersetOf(tenantConnectionStrings))
                        {
                            await MigrateDatabaseSchemaAsync(tenant);

                            migratedDatabaseSchemas.AddIfNotContains(tenantConnectionStrings);
                        }
                    }

                    await SeedDataAsync(tenant);
                }

                if (hasOwnDatabase)
                {
                    report.Add(new MigrationResult(tenant.Name, true, null));
                }

                Logger.LogInformation($"Successfully completed {tenant.Name} tenant database migrations.");
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, $"The {tenant.Name} tenant database migration failed.");
                report.Add(new MigrationResult(tenant.Name, false, Describe(ex)));
            }
        }

        Logger.LogInformation(report.HasFailures
            ? "Database migrations completed with failures."
            : "Successfully completed all database migrations.");

        return report;
    }

    /// <summary>An error message that is safe to print: any password in it is masked.</summary>
    private static string Describe(Exception ex)
    {
        var message = ex.GetBaseException().Message;
        return message.Contains("password", StringComparison.OrdinalIgnoreCase)
               || message.Contains("pwd", StringComparison.OrdinalIgnoreCase)
            ? ConnectionStringMasker.Mask(message)
            : message;
    }

    private async Task MigrateDatabaseSchemaAsync(Tenant? tenant = null)
    {
        Logger.LogInformation(
            $"Migrating schema for {(tenant == null ? "host" : tenant.Name + " tenant")} database...");
        
        foreach (var migrator in _dbSchemaMigrators)
        {
            await migrator.MigrateAsync();
        }
    }

    private async Task SeedDataAsync(Tenant? tenant = null)
    {
        Logger.LogInformation($"Executing {(tenant == null ? "host" : tenant.Name + " tenant")} database seed...");
        
        await _dataSeeder.SeedAsync(new DataSeedContext(tenant?.Id)
            .WithProperty(IdentityDataSeedContributor.AdminEmailPropertyName,
                WellStrapConsts.AdminEmailDefaultValue)
            .WithProperty(IdentityDataSeedContributor.AdminPasswordPropertyName,
                AdminPassword.For(_configuration))
        );
    }

    private bool AddInitialMigrationIfNotExist()
    {
        try
        {
            if (!DbMigrationsProjectExists())
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }

        try
        {
            if (!MigrationsFolderExists())
            {
                AddInitialMigration();
                return true;
            }
            else
            {
                return false;
            }
        }
        catch (Exception e)
        {
            Logger.LogWarning("Couldn't determinate if any migrations exist : " + e.Message);
            return false;
        }
    }

    private bool DbMigrationsProjectExists()
    {
        var dbMigrationsProjectFolder = GetEntityFrameworkCoreProjectFolderPath();

        return dbMigrationsProjectFolder != null;
    }

    private bool MigrationsFolderExists()
    {
        var dbMigrationsProjectFolder = GetEntityFrameworkCoreProjectFolderPath();

        return dbMigrationsProjectFolder != null && Directory.Exists(Path.Combine(dbMigrationsProjectFolder, "Migrations"));
    }

    private void AddInitialMigration()
    {
        Logger.LogInformation("Creating initial migration...");

        var procStartInfo = new ProcessStartInfo
        {
            FileName = "abp",
            ArgumentList =
            {
                "create-migration-and-run-migrator",
                GetEntityFrameworkCoreProjectFolderPath()!
            }
        };

        try
        {
            Process.Start(procStartInfo);
        }
        catch (Exception)
        {
            throw new Exception("Couldn't run ABP CLI...");
        }
    }

    private string? GetEntityFrameworkCoreProjectFolderPath()
    {
        var slnDirectoryPath = GetSolutionDirectoryPath();

        if (slnDirectoryPath == null)
        {
            throw new Exception("Solution folder not found!");
        }

        var srcDirectoryPath = Path.Combine(slnDirectoryPath, "src");

        return Directory.GetDirectories(srcDirectoryPath)
            .FirstOrDefault(d => d.EndsWith(".EntityFrameworkCore"));
    }

    private string? GetSolutionDirectoryPath()
    {
        var currentDirectory = new DirectoryInfo(Directory.GetCurrentDirectory());

        while (currentDirectory != null && Directory.GetParent(currentDirectory.FullName) != null)
        {
            currentDirectory = Directory.GetParent(currentDirectory.FullName);

            if (currentDirectory != null && Directory.GetFiles(currentDirectory.FullName).FirstOrDefault(f => f.EndsWith(".sln") || f.EndsWith(".slnx")) != null)
            {
                return currentDirectory.FullName;
            }
        }

        return null;
    }
}
