using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Access;

public interface IUserAccessAppService : IApplicationService
{
    /// <summary>Every limited user, with counts by kind.</summary>
    Task<ListResultDto<UserAccessSummaryDto>> GetListAsync();

    Task<UserAccessDto> GetAsync(Guid id);

    /// <summary>Replaces a user's switch and assignments. Not allowed for one's own.</summary>
    Task<UserAccessDto> UpdateAsync(Guid id, UserAccessDto input);

    /// <summary>How many wells and batteries a selection reaches, without saving it.</summary>
    Task<AccessPreviewDto> PreviewAsync(UserAccessDto input);

    /// <summary>What the current user is limited to.</summary>
    Task<MyAccessDto> GetMineAsync();

    /// <summary>
    /// Wells to name one by one in someone's access: up to twenty that the well list's own search
    /// finds for the text, among the wells the caller can see. Fewer than two characters finds nothing.
    /// </summary>
    Task<ListResultDto<AccessWellDto>> GetWellsAsync(string? filter);
}
