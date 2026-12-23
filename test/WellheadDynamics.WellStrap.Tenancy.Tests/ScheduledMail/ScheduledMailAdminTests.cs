using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.ScheduledMail;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>Under Setup: the tenant's switch, and what everyone has scheduled.</summary>
public class ScheduledMailAdminTests : ScheduledMailTestBase
{
    private IScheduledMailAdminAppService Admin => GetRequiredService<IScheduledMailAdminAppService>();

    [Fact]
    public async Task Whoever_holds_Setup_sees_what_everyone_scheduled_and_can_stop_any_of_it()
    {
        var tenant = await TenantAsync("sma-everyone");
        ScheduledMailing today = null!, failures = null!, idles = null!, orphan = null!;
        await InTenantAsync(tenant, async () =>
        {
            var ann = await UserAsync("ann");
            var idle = await UserAsync("idle", active: false);
            var gone = Guid.NewGuid();
            today = await AddAsync(ann, TodayMail());
            failures = await AddAsync(ann, ReportMail("failures"));
            idles = await AddAsync(idle, TodayMail());
            orphan = await AddAsync(gone, ReportMail("a-report-since-removed"));
            await RunAsync(2);
        });

        // Another request, later.
        await InTenantAsync(tenant, async () =>
        {
            var all = await Admin.GetAsync();

            (all.IsOn, all.MailIsSetUp).ShouldBe((true, true));
            var day = Today.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);
            all.Everyone.Select(x => (x.Id, x.UserName, x.UserIsActive, x.What, x.WhenText, x.LastText)).ShouldBe(new[]
            {
                (today.Id, "ann", true, "Today", "Every day at 6:00 AM", $"{day} · Sent"),
                (failures.Id, "ann", true, "Failures", "Every day at 6:00 AM", $"{day} · Sent"),
                (idles.Id, "idle", false, "Today", "Every day at 6:00 AM", $"{day} · Not sent: The account it belongs to is not active."),
                (orphan.Id, "(deleted)", false, "a-report-since-removed", "Every day at 6:00 AM", $"{day} · Not sent: The account it belongs to is not active.")
            });

            await Admin.StopAsync(idles.Id);
            await Admin.StopAsync(orphan.Id);
            (await Admin.GetAsync()).Everyone.Select(x => x.Id).ShouldBe(new[] { today.Id, failures.Id });
            await Should.ThrowAsync<EntityNotFoundException>(() => Admin.StopAsync(Guid.NewGuid()));
        });
    }

    [Fact]
    public async Task The_switch_is_the_tenants()
    {
        var tenant = await TenantAsync("sma-switch");
        var other = await TenantAsync("sma-other");
        await InTenantAsync(tenant, async () =>
        {
            (await Admin.SetAsync(new SetScheduledMailDto { On = false })).IsOn.ShouldBeFalse();
            (await Admin.GetAsync()).IsOn.ShouldBeFalse();
        });
        await InTenantAsync(other, async () => (await Admin.GetAsync()).IsOn.ShouldBeTrue());
        await InTenantAsync(tenant, async () => (await Admin.SetAsync(new SetScheduledMailDto { On = true })).IsOn.ShouldBeTrue());
    }

    [Fact]
    public async Task Without_Setup_it_is_refused_and_the_host_side_has_none()
    {
        var tenant = await TenantAsync("sma-refused");
        await InTenantAsync(tenant, async () =>
        {
            using (Permissions.Deny(WellStrapPermissions.Setup))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => Admin.GetAsync());
                await Should.ThrowAsync<AbpAuthorizationException>(() => Admin.SetAsync(new SetScheduledMailDto { On = false }));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Admin.StopAsync(Guid.NewGuid()));
            }
        });
        (await Should.ThrowAsync<BusinessException>(() => Admin.GetAsync())).Code.ShouldBe("WellStrap:ScheduledMail:TenantOnly");
    }
}
