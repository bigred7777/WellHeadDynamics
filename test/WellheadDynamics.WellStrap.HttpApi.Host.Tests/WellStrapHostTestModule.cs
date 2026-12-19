using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.AspNetCore.Security.Claims;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using WellheadDynamics.WellStrap.Tenancy;

namespace WellheadDynamics.WellStrap.Host;

[DependsOn(
    typeof(WellStrapHttpApiHostModule),
    typeof(WellStrapTenancyTestModule)
)]
public class WellStrapHostTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Tests call application services directly, with no signed-in user.
        // This must be registered after the host module's own authorization.
        context.Services.AddAlwaysAllowAuthorization();

        // The shared test base signs every call in as a fake user. HTTP tests
        // need the request's real (anonymous) identity, or the tenant would be
        // taken from the fake user instead of from the subdomain.
        context.Services.Replace(
            ServiceDescriptor.Singleton<ICurrentPrincipalAccessor, HttpContextCurrentPrincipalAccessor>());

        // No test sends mail. What the site asks to be sent is kept, to be looked at.
        context.Services.AddSingleton<RecordingEmailSender>();
        context.Services.Replace(ServiceDescriptor.Singleton<Volo.Abp.Emailing.IEmailSender>(
            services => services.GetRequiredService<RecordingEmailSender>()));
    }
}
