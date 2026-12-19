using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Sqlite;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Data;
using WellheadDynamics.WellStrap.EntityFrameworkCore;
using WellheadDynamics.WellStrap.Tenants;

namespace WellheadDynamics.WellStrap.Tenancy;

[DependsOn(
    typeof(WellStrapApplicationModule),
    typeof(WellStrapEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCoreSqliteModule),
    typeof(WellStrapTestBaseModule)
)]
public class WellStrapTenancyTestModule : AbpModule
{
    private TestDatabases? _databases;

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<FeatureManagementOptions>(options =>
        {
            options.SaveStaticFeaturesToDatabase = false;
            options.IsDynamicFeatureStoreEnabled = false;
        });
        Configure<PermissionManagementOptions>(options =>
        {
            options.SaveStaticPermissionsToDatabase = false;
            options.IsDynamicPermissionStoreEnabled = false;
        });
        // Otherwise ABP saves its setting definitions on a background task at start-up,
        // writing to the host database while the test is using it.
        Configure<SettingManagementOptions>(options =>
        {
            options.SaveStaticSettingsToDatabase = false;
            options.IsDynamicSettingStoreEnabled = false;
        });
        context.Services.AddAlwaysDisableUnitOfWorkTransaction();

        _databases = new TestDatabases();
        context.Services.AddSingleton(_databases);
        context.Services.AddSingleton<TestMigrationFaults>();

        context.Services.AddSingleton<TestPermissions>();
        context.Services.RemoveAll<Volo.Abp.Authorization.IMethodInvocationAuthorizationService>();
        context.Services.AddTransient<Volo.Abp.Authorization.IMethodInvocationAuthorizationService, TestMethodAuthorization>();

        context.Services.RemoveAll<Volo.Abp.Authorization.Permissions.IPermissionChecker>();
        context.Services.AddTransient<Volo.Abp.Authorization.Permissions.IPermissionChecker, TestPermissionChecker>();

        context.Services.RemoveAll<IWellStrapDbSchemaMigrator>();
        context.Services.AddTransient<IWellStrapDbSchemaMigrator, TestSchemaMigrator>();

        context.Services.AddSingleton<TestCheckFaults>();
        context.Services.RemoveAll<IWellStrapDbSchemaChecker>();
        context.Services.AddTransient<IWellStrapDbSchemaChecker, TestSchemaChecker>();

        context.Services.RemoveAll<ITenantDatabaseConnectionTester>();
        context.Services.AddTransient<ITenantDatabaseConnectionTester, FakeConnectionTester>();

        var sqlServer = TestDatabaseMode.SqlServerConnectionString;
        Configure<AbpDbConnectionOptions>(options =>
        {
            options.ConnectionStrings.Default = sqlServer ?? _databases.HostConnectionString;
        });
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(c =>
            {
                if (sqlServer == null)
                {
                    c.UseSqlite();
                }
                else
                {
                    c.UseSqlServer();
                }

                // Lets a test count the rows a piece of work reads; it counts nothing unless a test asks.
                c.DbContextOptions.AddInterceptors(new RowsRead());
            });
        });

        if (sqlServer != null)
        {
            // On SQL Server the tables come from the migrations the check has already applied.
            return;
        }

        // The host tables must exist before WellStrapTestBaseModule seeds on startup.
        using var hostContext = new WellStrapDbContext(
            new DbContextOptionsBuilder<WellStrapDbContext>()
                .UseSqlite(_databases.HostConnectionString)
                .Options);
        hostContext.GetService<IRelationalDatabaseCreator>().CreateTables();
    }

    public override void OnApplicationShutdown(ApplicationShutdownContext context)
    {
        _databases?.Dispose();
    }
}
