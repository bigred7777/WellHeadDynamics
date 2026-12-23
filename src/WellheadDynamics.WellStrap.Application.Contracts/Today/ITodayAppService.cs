using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Today;

/// <summary>What needs a look this morning, and the limits that decide it.</summary>
public interface ITodayAppService : IApplicationService
{
    Task<TodayLimitsDto> GetLimitsAsync();

    /// <summary>Needs Setup. All three are saved, or none.</summary>
    Task<TodayLimitsDto> UpdateLimitsAsync(TodayLimitsDto input);
}
