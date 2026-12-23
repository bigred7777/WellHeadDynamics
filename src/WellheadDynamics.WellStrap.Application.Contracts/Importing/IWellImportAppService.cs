using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>
/// Adds many wells at once from an Excel file. For someone who holds Setup, may edit wells, and is
/// not limited to part of the organization. It only adds: nothing that exists is changed or removed.
/// </summary>
public interface IWellImportAppService : IApplicationService
{
    /// <summary>The limits, and every load so far.</summary>
    Task<WellImportPageDto> GetAsync();

    /// <summary>The workbook to fill in, with this organization's statuses, classes and lift types.</summary>
    Task<IRemoteStreamContent> GetTemplateAsync();

    /// <summary>Reads the file and says what loading it would do. Writes nothing and keeps nothing.</summary>
    Task<WellImportCheckDto> CheckAsync(IRemoteStreamContent file);

    /// <summary>Checks the file afresh and, if no row is wrong and there is a well to add, adds all of it.</summary>
    Task<WellImportResultDto> LoadAsync(IRemoteStreamContent file);
}
