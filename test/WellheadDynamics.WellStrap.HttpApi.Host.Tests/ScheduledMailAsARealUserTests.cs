using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Authorization.Permissions;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.ScheduledMail;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// With the real sign-in, roles and permissions: a scheduled mail carries what its owner's roles
/// allow at the moment it is sent, though nobody is signed in when it is worked out.
/// </summary>
public class ScheduledMailAsARealUserTests : WellStrapHostTestBase
{
    private RecordingEmailSender Mail => Real.Services.GetRequiredService<RecordingEmailSender>();

    private WebApplicationFactory<global::Program>? _real;

    /// <summary>
    /// The host as it is, but for one thing: the tests' stand-in that grants every permission is
    /// taken out again, so that what a person may do is decided by their roles, as it is in use.
    /// </summary>
    private WebApplicationFactory<global::Program> Real => _real ??= Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        services.Replace(ServiceDescriptor.Transient<IPermissionChecker, PermissionChecker>())));

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> work)
    {
        using var scope = Real.Services.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(tenantId))
        using (var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var result = await work(services);
            await uow.CompleteAsync();
            return result;
        }
    }

    private static async Task<Guid> UserAsync(IServiceProvider services, string name, string? role)
    {
        var tenant = services.GetRequiredService<ICurrentTenant>().Id;
        var users = services.GetRequiredService<IdentityUserManager>();
        var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@caprock.test", tenant);
        (await users.CreateAsync(user, "1q2w3E*")).Succeeded.ShouldBeTrue();
        if (role != null)
        {
            (await users.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
        }

        return user.Id;
    }

    [Fact]
    public async Task A_mail_carries_what_its_owners_roles_allow_when_it_is_sent()
    {
        var tenant = (await Real.Services.GetRequiredService<ITenantAdminAppService>().CreateAsync(new CreateTenantDto
        {
            Name = "caprock", Tier = TenantTier.Shared, AdminEmailAddress = "admin@caprock.test", AdminPassword = "1q2w3E*"
        })).Id;
        var (pumper, gauger, nobody) = await InTenantAsync(tenant, async services =>
        {
            var roles = services.GetRequiredService<IdentityRoleManager>();
            (await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), "Gauger", tenant))).Succeeded.ShouldBeTrue();
            await services.GetRequiredService<IPermissionManager>().SetForRoleAsync("Gauger", WellStrapPermissions.Gauging.Default, true);
            return (await UserAsync(services, "pat", "Pumper"), await UserAsync(services, "gil", "Gauger"), await UserAsync(services, "ned", null));
        });
        var mails = await InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<ScheduledMailManager>();
            var repository = services.GetRequiredService<IRepository<ScheduledMailing, Guid>>();
            var values = new ScheduledMailValues(ScheduledMailKind.Today, null, ReportChoices.None, MailFrequency.Daily, 6, MailDays.Every, false);
            var ids = new System.Collections.Generic.List<Guid>();
            foreach (var user in new[] { pumper, gauger, nobody })
            {
                ids.Add((await repository.InsertAsync(await manager.CreateAsync(user, values))).Id);
            }

            return ids;
        });

        var outcomes = new System.Collections.Generic.List<MailSend>();
        foreach (var mail in mails)
        {
            // No unit of work and nobody signed in, as the worker calls it.
            using var scope = Real.Services.CreateScope();
            using (scope.ServiceProvider.GetRequiredService<ICurrentTenant>().Change(tenant))
            {
                outcomes.Add(await scope.ServiceProvider.GetRequiredService<ScheduledMailRunner>().SendNowAsync(mail));
            }
        }

        outcomes.Select(x => x.Outcome).ShouldBe(new[] { MailOutcome.Sent, MailOutcome.Sent, MailOutcome.NotSent });
        outcomes[2].Note.ShouldBe("You may no longer see anything Today shows.");
        Mail.Sent.Select(x => x.To).ShouldBe(new[] { "pat@caprock.test", "gil@caprock.test" });

        var forPumper = Mail.Sent[0];
        forPumper.Subject.ShouldBe("Today at caprock: nothing to show");
        foreach (var title in new[] { "Down now", "No gauge yesterday", "Well tests overdue", "Under target", "Pumping units due", "Failed again" })
        {
            forPumper.Text.ShouldContain($"0 {title}\n");
        }

        // The tenant's own address, under /app.
        forPumper.Text.ShouldContain("Open Today in WellStrap: https://caprock.wellstrap.test/app/\n");
        forPumper.Text.ShouldContain("Change or stop it in My mail: https://caprock.wellstrap.test/app/my-mail");
        forPumper.Html.ShouldContain("href=\"https://caprock.wellstrap.test/app/\"");

        var forGauger = Mail.Sent[1];
        forGauger.Text.ShouldContain("0 No gauge yesterday\n");
        forGauger.Text.ShouldContain("0 Well tests overdue\n");
        foreach (var title in new[] { "Down now", "Under target", "Pumping units due", "Failed again" })
        {
            forGauger.Text.ShouldNotContain(title);
            forGauger.Html.ShouldNotContain(title);
        }
    }
}
