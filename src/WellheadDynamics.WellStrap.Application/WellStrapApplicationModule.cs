using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Account;
using Volo.Abp.Identity;
using Volo.Abp.Mapperly;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Modularity;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.TenantManagement;
using System.Linq;
using WellheadDynamics.WellStrap.Reports;

namespace WellheadDynamics.WellStrap;

[DependsOn(
    typeof(WellStrapDomainModule),
    typeof(WellStrapApplicationContractsModule),
    typeof(AbpPermissionManagementApplicationModule),
    typeof(AbpFeatureManagementApplicationModule),
    typeof(AbpIdentityApplicationModule),
    typeof(AbpAccountApplicationModule),
    typeof(AbpTenantManagementApplicationModule),
    typeof(AbpSettingManagementApplicationModule)
    )]
public class WellStrapApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Every report in this assembly is a report: writing the class is all it takes to add one. They are
        // registered under their base type as well as their own, which the naming convention would not do.
        foreach (var type in typeof(WellStrapApplicationModule).Assembly.GetTypes()
                     .Where(x => !x.IsAbstract && typeof(Report).IsAssignableFrom(x))
                     .OrderBy(x => x.FullName, System.StringComparer.Ordinal))
        {
            context.Services.AddTransient(typeof(Report), type);
        }

        // A forgotten-password link works for as long as its message says. The framework gives
        // these links their own token provider with its own lifetime; this is that one.
        Configure<AbpPasswordResetTokenProviderOptions>(options =>
            options.TokenLifespan = Emailing.PasswordMessage.ResetTokensLast);
    }
}
