using Microsoft.EntityFrameworkCore;
using System;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Uow;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.SqlServer;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;
using Volo.Abp.Studio;

namespace WellheadDynamics.WellStrap.EntityFrameworkCore;

[DependsOn(
    typeof(WellStrapDomainModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule),
    typeof(AbpSettingManagementEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCoreSqlServerModule),
    typeof(AbpBackgroundJobsEntityFrameworkCoreModule),
    typeof(AbpAuditLoggingEntityFrameworkCoreModule),
    typeof(AbpFeatureManagementEntityFrameworkCoreModule),
    typeof(AbpIdentityEntityFrameworkCoreModule),
    typeof(AbpOpenIddictEntityFrameworkCoreModule),
    typeof(AbpTenantManagementEntityFrameworkCoreModule),
    typeof(BlobStoringDatabaseEntityFrameworkCoreModule)
    )]
public class WellStrapEntityFrameworkCoreModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {

        WellStrapEfCoreEntityExtensionMappings.Configure();
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<WellStrapDbContext>(options =>
        {
                /* Remove "includeAllEntities: true" to create
                 * default repositories only for aggregate roots */
            options.AddDefaultRepositories(includeAllEntities: true);
            options.Entity<WellheadDynamics.WellStrap.Wells.Well>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Wellbores));
            options.Entity<WellheadDynamics.WellStrap.Wells.Completion>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Assignments).Include(x => x.Interests));
            options.Entity<WellheadDynamics.WellStrap.Wells.TubularString>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Components));
            options.Entity<WellheadDynamics.WellStrap.Wells.CementJob>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Stages));
            options.Entity<WellheadDynamics.WellStrap.Wells.WellEvent>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Days));
            options.Entity<WellheadDynamics.WellStrap.Gauging.StrapTable>(o =>
                o.DefaultWithDetailsFunc = q => q.Include(x => x.Rows));
        });

        if (AbpStudioAnalyzeHelper.IsInAnalyzeMode)
        {
            return;
        }

        Configure<AbpDbContextOptions>(options =>
        {
            /* The main point to change your DBMS.
             * See also WellStrapDbContextFactory for EF Core tooling. */

            options.UseSqlServer();

        });
        
    }
}
