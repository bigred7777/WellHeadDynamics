using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using WellheadDynamics.WellStrap.Permissions;

namespace WellheadDynamics.WellStrap.Today;

[Authorize]
public class TodayAppService : WellStrapAppService, ITodayAppService
{
    private readonly TodayLimitsReader _limits;

    public TodayAppService(TodayLimitsReader limits)
    {
        _limits = limits;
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
