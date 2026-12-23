using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Today;

/// <summary>What needs a look this morning, and the limits that decide it.</summary>
public interface ITodayAppService : IApplicationService
{
    /// <summary>For a tenant's user. Counts only the wells that user may see.</summary>
    Task<TodayDto> GetAsync();

    Task<TodayLimitsDto> GetLimitsAsync();

    /// <summary>Needs Setup. All three are saved, or none.</summary>
    Task<TodayLimitsDto> UpdateLimitsAsync(TodayLimitsDto input);
}
