using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Wells;

public interface IWellsAppService : IApplicationService
{
    /// <summary>Creates the well, its first wellbore, its first completion and the first assignment together.</summary>
    Task<WellOverviewDto> CreateAsync(CreateWellDto input);

    /// <summary>One row per well. Filtering, sorting and paging happen on the server.</summary>
    Task<PagedResultDto<WellListItemDto>> GetListAsync(WellListInput input);

    Task<WellOverviewDto> GetAsync(Guid id);

    Task<WellOverviewDto> UpdateAsync(Guid id, UpdateWellDto input);

    /// <summary>Deletes the well with its wellbores and completions.</summary>
    Task DeleteAsync(Guid id);

    Task<WellOverviewDto> AddWellboreAsync(Guid id, SaveWellboreDto input);

    Task<WellOverviewDto> UpdateWellboreAsync(Guid id, Guid wellboreId, SaveWellboreDto input);
    Task<WellOverviewDto> UpdateWellboreLocationAsync(Guid id, Guid wellboreId, SaveWellboreLocationDto input);

    Task<WellOverviewDto> DeleteWellboreAsync(Guid id, Guid wellboreId, bool confirmLeavesAccess = false);

    Task<WellOverviewDto> AddCompletionAsync(Guid id, Guid wellboreId, SaveCompletionDto input);

    Task<WellOverviewDto> UpdateCompletionAsync(Guid id, Guid completionId, SaveCompletionDto input);

    Task<WellOverviewDto> DeleteCompletionAsync(Guid id, Guid completionId, bool confirmLeavesAccess = false);

    /// <summary>Adds an entry to the completion's history with a new effective date.</summary>
    Task<WellOverviewDto> RecordChangeAsync(Guid id, Guid completionId, SaveAssignmentDto input);

    /// <summary>
    /// Records a new status for a completion from a date. Everything else about the completion stays
    /// as it stood on that date. For someone who may change status but not edit the well.
    /// </summary>
    Task<WellOverviewDto> ChangeStatusAsync(Guid id, Guid completionId, ChangeStatusDto input);

    /// <summary>The completion's interests from a date. The entry before it applies up to the day before.</summary>
    Task<WellOverviewDto> RecordInterestAsync(Guid id, Guid completionId, SaveInterestDto input);

    /// <summary>Puts an entry of interests right, its date included.</summary>
    Task<WellOverviewDto> CorrectInterestAsync(Guid id, Guid completionId, Guid entryId, SaveInterestDto input);

    /// <summary>Takes an entry of interests away. The last one may go too.</summary>
    Task<WellOverviewDto> DeleteInterestAsync(Guid id, Guid completionId, Guid entryId);

    /// <summary>Changes an existing entry of the completion's history.</summary>
    Task<WellOverviewDto> CorrectAssignmentAsync(Guid id, Guid completionId, Guid assignmentId, SaveAssignmentDto input);

    Task<WellOverviewDto> DeleteAssignmentAsync(Guid id, Guid completionId, Guid assignmentId, bool confirmLeavesAccess = false);
}
