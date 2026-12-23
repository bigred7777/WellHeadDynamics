using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Today;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Today;

/// <summary>The three numbers a tenant keeps that decide what the Today page marks.</summary>
public class TodayLimitsTests : WellsTestBase
{
    private ITodayAppService Service => GetRequiredService<ITodayAppService>();

    private static (int, int, int) Of(TodayLimitsDto x) => (x.DaysDown, x.DaysBetweenTests, x.PercentUnderTarget);

    private static TodayLimitsDto Limits(int daysDown = 7, int daysBetweenTests = 90, int percentUnderTarget = 20) =>
        new() { DaysDown = daysDown, DaysBetweenTests = daysBetweenTests, PercentUnderTarget = percentUnderTarget };

    [Fact]
    public async Task A_tenant_starts_with_seven_ninety_and_twenty_and_keeps_its_own()
    {
        var one = await NewTenantAsync("tl-one");
        var two = await NewTenantAsync("tl-two");

        await InTenantAsync(one, async () =>
        {
            Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20));
            Of(await Service.UpdateLimitsAsync(Limits(3, 45, 10))).ShouldBe((3, 45, 10));
            Of(await Service.GetLimitsAsync()).ShouldBe((3, 45, 10));
        });
        await InTenantAsync(two, async () => Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20)));
        await InTenantAsync(one, async () =>
        {
            // Putting the defaults back is saving them.
            await Service.UpdateLimitsAsync(Limits());
            Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20));
        });
    }

    [Theory]
    [InlineData(0, 90, 20, "Days down before a well is marked", 1, 365)]
    [InlineData(366, 90, 20, "Days down before a well is marked", 1, 365)]
    [InlineData(7, 0, 20, "Days between well tests", 1, 730)]
    [InlineData(7, 731, 20, "Days between well tests", 1, 730)]
    [InlineData(7, 90, 0, "Percent under target", 1, 100)]
    [InlineData(7, 90, 101, "Percent under target", 1, 100)]
    public async Task A_limit_outside_its_range_is_refused_and_nothing_is_saved(int down, int tests, int percent, string limit, int from, int to)
    {
        var tenant = await NewTenantAsync($"tl-range-{down}-{tests}-{percent}");
        await InTenantAsync(tenant, async () =>
        {
            var refused = await Should.ThrowAsync<BusinessException>(() => Service.UpdateLimitsAsync(Limits(down, tests, percent)));

            refused.Code.ShouldBe("WellStrap:Today:LimitOutOfRange");
            (refused.Data["Limit"], refused.Data["From"], refused.Data["To"]).ShouldBe((limit, from, to));
            Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20));
        });
    }

    [Fact]
    public async Task Each_limit_is_accepted_at_both_ends_of_its_range()
    {
        var tenant = await NewTenantAsync("tl-ends");
        await InTenantAsync(tenant, async () =>
        {
            Of(await Service.UpdateLimitsAsync(Limits(1, 1, 1))).ShouldBe((1, 1, 1));
            Of(await Service.UpdateLimitsAsync(Limits(365, 730, 100))).ShouldBe((365, 730, 100));
        });
    }

    [Fact]
    public async Task Anyone_may_read_them_and_only_a_holder_of_Setup_may_change_them()
    {
        var tenant = await NewTenantAsync("tl-setup");
        await InTenantAsync(tenant, async () =>
        {
            using (Permissions.Deny(WellStrapPermissions.Setup))
            {
                Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.UpdateLimitsAsync(Limits(3)));
            }

            Of(await Service.GetLimitsAsync()).ShouldBe((7, 90, 20));
        });
    }

    [Fact]
    public async Task The_host_side_has_none()
    {
        (await Should.ThrowAsync<BusinessException>(() => Service.GetLimitsAsync())).Code.ShouldBe("WellStrap:Today:TenantOnly");
        (await Should.ThrowAsync<BusinessException>(() => Service.UpdateLimitsAsync(Limits()))).Code.ShouldBe("WellStrap:Today:TenantOnly");
    }
}
