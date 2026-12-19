using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>The host side's look at how the site sends mail, and a test of it.</summary>
public interface IEmailAppService : IApplicationService
{
    Task<EmailStatusDto> GetAsync();

    /// <summary>Sends one test message to the caller's own address and says what happened.</summary>
    Task<EmailTestResultDto> SendTestAsync();
}
