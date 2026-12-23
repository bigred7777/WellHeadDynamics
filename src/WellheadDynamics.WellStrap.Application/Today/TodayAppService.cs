using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Authorization.Permissions;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Reports;

namespace WellheadDynamics.WellStrap.Today;

[Authorize]
public class TodayAppService : WellStrapAppService, ITodayAppService
{
    private readonly TodayLimitsReader _limits;
    private readonly TodayCards _cards;
    private readonly ReportWorld _world;
    private readonly IPermissionChecker _permissions;

    public TodayAppService(TodayLimitsReader limits, TodayCards cards, ReportWorld world, IPermissionChecker permissions)
    {
        _permissions = permissions;
        _limits = limits;
        _cards = cards;
        _world = world;
    }

    /// <summary>
    /// Worked out now, for the person asking: only the wells and batteries they may see, and only the
    /// cards for data they may see. Nothing is stored.
    /// </summary>
    public virtual async Task<TodayDto> GetAsync()
    {
        if (CurrentTenant.Id == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Today.TenantOnly);
        }

        var limits = await _limits.GetAsync();
        var moment = await TenantClock.NowAsync();
        var today = moment.Today;
        var wells = await _permissions.IsGrantedAsync(WellStrapPermissions.Wells.Default);
        var gauging = await _permissions.IsGrantedAsync(WellStrapPermissions.Gauging.Default);
        var production = await _permissions.IsGrantedAsync(WellStrapPermissions.Production.Default);

        var result = new TodayDto
        {
            Date = today,
            WorkedOutAtText = $"{moment.Now.ToString("h:mm tt", CultureInfo.InvariantCulture)} {moment.ShortName}",
            Limits = ToDto(limits),
            MayRunReports = await _permissions.IsGrantedAsync(WellStrapPermissions.Reports)
        };
        if (!wells && !gauging && !production)
        {
            return result;
        }

        await _world.LoadAsync(await Scope.VisibleWellIdsAsync(), await Scope.VisibleBatteryIdsAsync());
        result.Wells = _world.Wells.Count;

        // In the page's order. The cards made from reports load the world again for themselves.
        if (wells)
        {
            result.Cards.Add(await _cards.DownNowAsync(_world, moment, limits));
        }

        if (gauging)
        {
            result.Cards.Add(await _cards.NoGaugeAsync(_world, today.AddDays(-1)));
            result.Cards.Add(await _cards.TestsOverdueAsync(_world, today, limits));
        }

        if (production)
        {
            result.Cards.Add(await _cards.UnderTargetAsync(today, limits));
        }

        if (wells)
        {
            result.Cards.Add(await _cards.UnitsDueAsync(today));
            result.Cards.Add(await _cards.FailedAgainAsync(today));
        }

        result.Things = result.Cards.Sum(x => x.Count);
        return result;
    }

    public virtual async Task<TodayLimitsDto> GetLimitsAsync() => ToDto(await _limits.GetAsync());

    [Authorize(WellStrapPermissions.Setup)]
    public virtual async Task<TodayLimitsDto> UpdateLimitsAsync(TodayLimitsDto input)
    {
        await _limits.SetAsync(new TodayLimits(input.DaysDown, input.DaysBetweenTests, input.PercentUnderTarget));
        return ToDto(await _limits.GetAsync());
    }

    private static TodayLimitsDto ToDto(TodayLimits limits) =>
        new() { DaysDown = limits.DaysDown, DaysBetweenTests = limits.DaysBetweenTests, PercentUnderTarget = limits.PercentUnderTarget };
}
