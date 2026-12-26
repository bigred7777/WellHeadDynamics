using Volo.Abp.BackgroundWorkers;
using System.Threading.Tasks;
﻿using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using OpenIddict.Validation.AspNetCore;
using OpenIddict.Server.AspNetCore;
using WellheadDynamics.WellStrap.EntityFrameworkCore;
using WellheadDynamics.WellStrap.MultiTenancy;
using WellheadDynamics.WellStrap.Security;
using WellheadDynamics.WellStrap.HealthChecks;
using Microsoft.OpenApi;
using Volo.Abp;
using Volo.Abp.Studio;
using Volo.Abp.Account;
using Volo.Abp.Account.Web;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Autofac;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.VirtualFileSystem;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Basic;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Basic.Bundling;
using Microsoft.AspNetCore.Hosting;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Identity;
using Volo.Abp.OpenIddict;
using Volo.Abp.Swashbuckle;
using Volo.Abp.Studio.Client.AspNetCore;
using Volo.Abp.Security.Claims;
using Volo.Abp.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc.Libs;
using Volo.Abp.ExceptionHandling;
using Volo.Abp.OpenIddict.WildcardDomains;
using Microsoft.AspNetCore.Http;
using WellheadDynamics.WellStrap.Tenancy;
using WellheadDynamics.WellStrap.Spa;

namespace WellheadDynamics.WellStrap;

[DependsOn(
    typeof(WellStrapHttpApiModule),
    typeof(AbpStudioClientAspNetCoreModule),
    typeof(AbpAspNetCoreMvcUiBasicThemeModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreMultiTenancyModule),
    typeof(WellStrapApplicationModule),
    typeof(WellStrapEntityFrameworkCoreModule),
    typeof(AbpAccountWebOpenIddictModule),
    typeof(AbpSwashbuckleModule),
    typeof(AbpAspNetCoreSerilogModule)
    )]
public class WellStrapHttpApiHostModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();
        var configuration = context.Services.GetConfiguration();

        PreConfigure<OpenIddictBuilder>(builder =>
        {
            builder.AddValidation(options =>
            {
                options.AddAudiences("WellStrap");
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        });

        // Each tenant signs in on its own subdomain, so the sign-in client's
        // redirect addresses are accepted on any subdomain of the product domain.
        var tenantDomainFormat = configuration["App:TenantDomainFormat"];
        if (!tenantDomainFormat.IsNullOrWhiteSpace())
        {
            PreConfigure<AbpOpenIddictWildcardDomainOptions>(options =>
            {
                options.EnableWildcardDomainSupport = true;
                options.WildcardDomainsFormat.Add("https://" + tenantDomainFormat);
            });
        }

        if (!hostingEnvironment.IsDevelopment())
        {
            PreConfigure<AbpOpenIddictAspNetCoreOptions>(options =>
            {
                options.AddDevelopmentEncryptionAndSigningCertificate = false;
            });

            PreConfigure<OpenIddictServerBuilder>(serverBuilder =>
            {
                // Supplied from outside: by thumbprint from the certificate store, or a file. See SignInCertificate.
                var certificate = SignInCertificate.LoadNow(configuration, hostingEnvironment.ContentRootPath);
                serverBuilder.AddSigningCertificate(certificate);
                serverBuilder.AddEncryptionCertificate(certificate);
                serverBuilder.SetIssuer(new Uri(configuration["AuthServer:Authority"]!));
            });
        }
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        var keysFolder = CookieKeys.FolderFor(configuration, hostingEnvironment.EnvironmentName, hostingEnvironment.ContentRootPath);
        if (keysFolder != null)
        {
            using var said = new Serilog.Extensions.Logging.SerilogLoggerFactory(Serilog.Log.Logger);
            CookieKeys.Keep(context.Services, keysFolder, said.CreateLogger(typeof(CookieKeys).FullName!));
        }

        if (ProductionSwitches.ShowsPersonalDetails(configuration, hostingEnvironment.EnvironmentName))
        {
            Microsoft.IdentityModel.Logging.IdentityModelEventSource.ShowPII = true;
            Microsoft.IdentityModel.Logging.IdentityModelEventSource.LogCompleteSecurityArtifact = true;
        }

        if (!configuration.GetValue<bool>("AuthServer:RequireHttpsMetadata"))
        {
            Configure<OpenIddictServerAspNetCoreOptions>(options =>
            {
                options.DisableTransportSecurityRequirement = true;
            });
            
            Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });
        }

        if (hostingEnvironment.IsDevelopment())
        {
#pragma warning disable ASPDEPR003
            context.Services.AddRazorPages()
                .AddRazorRuntimeCompilation();
#pragma warning restore ASPDEPR003
        }

        ConfigureStudio(hostingEnvironment);
        ConfigureMultiTenancy(configuration);
        ConfigureAuthentication(context);
        ConfigureUrls(configuration);
        ConfigureBundles(hostingEnvironment);
        ConfigureConventionalControllers();
        ConfigureHealthChecks(context);
        if (ProductionSwitches.SwaggerIsOn(configuration, hostingEnvironment.EnvironmentName))
        {
            ConfigureSwagger(context, configuration);
        }
        ConfigureVirtualFileSystem(context);
        ConfigureCors(context, configuration);
    }

    private void ConfigureStudio(IHostEnvironment hostingEnvironment)
    {
        if (hostingEnvironment.IsProduction())
        {
            Configure<AbpStudioClientOptions>(options =>
            {
                options.IsLinkEnabled = false;
            });
        }
    }

    private void ConfigureMultiTenancy(IConfiguration configuration)
    {
        // WellStrap serves its own pages and does not ship the theme's client libraries.
        Configure<AbpMvcLibsOptions>(options =>
        {
            options.CheckLibs = false;
        });

        Configure<AbpTenantResolveOptions>(options =>
        {
            // A tenant is chosen by the signed-in user or by the subdomain, and
            // by nothing else. ABP's query string, route, header and cookie
            // resolvers are removed so a request cannot pick a tenant for itself.
            options.TenantResolvers.Clear();
            options.TenantResolvers.Add(new CurrentUserTenantResolveContributor());

            var tenantDomainFormat = configuration["App:TenantDomainFormat"];
            if (!tenantDomainFormat.IsNullOrWhiteSpace())
            {
                options.AddDomainTenantResolver(tenantDomainFormat!);
            }
        });

        Configure<AbpAspNetCoreMultiTenancyOptions>(options =>
        {
            options.MultiTenancyMiddlewareErrorPageBuilder = async (httpContext, exception) =>
            {
                // ABP reports an inactive tenant with this error code. Anything
                // else here means the subdomain matched no tenant.
                var isInactive = exception is IHasErrorCode { Code: InactiveTenantErrorCode };

                httpContext.Response.StatusCode = isInactive
                    ? StatusCodes.Status403Forbidden
                    : StatusCodes.Status404NotFound;
                httpContext.Response.ContentType = "text/html; charset=utf-8";
                await httpContext.Response.WriteAsync(isInactive
                    ? TenantErrorPages.TenantDeactivated
                    : TenantErrorPages.TenantNotFound);

                return true;
            };
        });
    }

    private const string InactiveTenantErrorCode = "Volo.AbpIo.MultiTenancy:010002";

    private void ConfigureAuthentication(ServiceConfigurationContext context)
    {
        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
        });
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
            options.RedirectAllowedUrls.AddRange(configuration["App:RedirectAllowedUrls"]?.Split(',') ?? Array.Empty<string>());
        });
    }

    private void ConfigureBundles(IHostEnvironment hostingEnvironment)
    {
        Configure<AbpBundlingOptions>(options =>
        {
            options.StyleBundles.Configure(
                BasicThemeBundles.Styles.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-styles.css");
                }
            );

            options.ScriptBundles.Configure(
                BasicThemeBundles.Scripts.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-scripts.js");
                    if (hostingEnvironment.IsDevelopment())
                    {
                        bundle.AddFiles("/dev-login-helper.js");
                    }
                }
            );
        });
    }


    private void ConfigureVirtualFileSystem(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        if (hostingEnvironment.IsDevelopment())
        {
            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.ReplaceEmbeddedByPhysical<WellStrapDomainSharedModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}WellheadDynamics.WellStrap.Domain.Shared"));
                options.FileSets.ReplaceEmbeddedByPhysical<WellStrapDomainModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}WellheadDynamics.WellStrap.Domain"));
                options.FileSets.ReplaceEmbeddedByPhysical<WellStrapApplicationContractsModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}WellheadDynamics.WellStrap.Application.Contracts"));
                options.FileSets.ReplaceEmbeddedByPhysical<WellStrapApplicationModule>(Path.Combine(hostingEnvironment.ContentRootPath, $"..{Path.DirectorySeparatorChar}WellheadDynamics.WellStrap.Application"));
            });
        }
    }

    private void ConfigureConventionalControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(WellStrapApplicationModule).Assembly);
        });
    }

    private static void ConfigureSwagger(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGenWithOidc(
            configuration["AuthServer:Authority"]!,
            ["WellStrap"],
            [AbpSwaggerOidcFlows.AuthorizationCode],
            null,
            options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "WellStrap API", Version = "v1" });
                options.DocInclusionPredicate((docName, description) => true);
                options.CustomSchemaIds(type => type.FullName);
            });
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                builder
                    .WithOrigins(
                        configuration["App:CorsOrigins"]?
                            .Split(",", StringSplitOptions.RemoveEmptyEntries)
                            .Select(o => o.Trim().RemovePostFix("/"))
                            .ToArray() ?? Array.Empty<string>()
                    )
                    .WithAbpExposedHeaders()
                    .SetIsOriginAllowedToAllowWildcardSubdomains()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    private void ConfigureHealthChecks(ServiceConfigurationContext context)
    {
        context.Services.AddWellStrapHealthChecks();
    }


    /// <summary>After every module has started, so the database is there when this looks at it.</summary>
    public override async Task OnPostApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        await base.OnPostApplicationInitializationAsync(context);
        await SignInAddressAtStartup.RunAsync(context.ServiceProvider);

        // Scheduled mail is sent from inside the site, while it runs. See docs/operations/deploying-to-shared-hosting.md.
        if (ScheduledMail.ScheduledMailWorker.IsOn(context.GetConfiguration()))
        {
            await context.AddBackgroundWorkerAsync<ScheduledMail.ScheduledMailWorker>();
        }
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        app.UseForwardedHeaders();

        var configuration = context.GetConfiguration();
        LimitSignInTries(app, configuration, context.ServiceProvider.GetRequiredService<ILogger<WellStrapHttpApiHostModule>>());
        if (HttpsOnly.IsOn(configuration, env.EnvironmentName))
        {
            var selfUrl = configuration["App:SelfUrl"]!;
            app.Use(async (http, next) =>
            {
                var request = http.Request;
                var to = HttpsOnly.RedirectFor(
                    request.IsHttps, request.Host.Host, request.PathBase + request.Path, request.QueryString.Value ?? "", selfUrl);
                if (to == null)
                {
                    await next();
                    return;
                }

                // 307 keeps the method and body, and is not remembered by browsers if the setting changes.
                http.Response.Redirect(to, permanent: false, preserveMethod: true);
            });
        }

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            app.UseErrorPage();
        }

        // The React app's files are built after the site, so they are served from disk.
        app.UseStaticFiles();
        app.UseRouting();
        app.MapAbpStaticAssets();
        app.UseAbpStudioLink();
        app.UseAbpSecurityHeaders();
        app.UseCors();
        app.UseAuthentication();
        app.UseAbpOpenIddictValidation();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();
        }

        app.UseAbpExceptionHandling();
        app.UseDynamicClaims();
        app.UseAuthorization();

        if (ProductionSwitches.SwaggerIsOn(context.GetConfiguration(), env.EnvironmentName))
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "WellStrap API");

                var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();
                options.OAuthClientId(configuration["AuthServer:SwaggerClientId"]);
            });
        }

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints(endpoints => endpoints.MapWellStrapSpa());
    }

    /// <summary>
    /// Holds one network address to so many tries a minute at signing in and asking for a reset link.
    /// A try over the limit is not looked at: the person is sent back to the page they came from,
    /// which tells them to wait. The address is the one the connection shows; a forwarded address is
    /// not trusted here, so behind a front end that hides visitors' addresses the limit must be off.
    /// </summary>
    private static void LimitSignInTries(IApplicationBuilder app, IConfiguration configuration, ILogger logger)
    {
        var (limit, problem) = WellheadDynamics.WellStrap.SignIn.SignInTries.PerMinute(configuration);
        if (problem != null)
        {
            logger.LogWarning("{Problem}", problem);
        }

        if (limit == 0)
        {
            logger.LogInformation("The limit on sign-in tries by network address is off.");
            return;
        }

        logger.LogInformation("One network address may make {Limit} a minute of sign-in tries.", limit);
        var limiter = new WellheadDynamics.WellStrap.SignIn.SignInTriesLimiter(limit);
        app.Use(async (http, next) =>
        {
            var request = http.Request;
            if (!WellheadDynamics.WellStrap.SignIn.SignInTries.Counted(request.Method, request.Path.Value))
            {
                await next();
                return;
            }

            var address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (limiter.Allow(address))
            {
                await next();
                return;
            }

            logger.LogWarning("A sign-in try from {Address} was refused: more than {Limit} in a minute.", address, limit);
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.QueryString.Value ?? "")
                .Where(x => x.Key != WellheadDynamics.WellStrap.SignIn.SignInTries.WaitQuery)
                .ToDictionary(x => x.Key, x => (string?)x.Value.ToString());
            query[WellheadDynamics.WellStrap.SignIn.SignInTries.WaitQuery] = WellheadDynamics.WellStrap.SignIn.SignInTries.WaitValue;
            http.Response.StatusCode = StatusCodes.Status303SeeOther;
            http.Response.Headers.Location = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(request.PathBase + request.Path, query);
        });
    }
}
