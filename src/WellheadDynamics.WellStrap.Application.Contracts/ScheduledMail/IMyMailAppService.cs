using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>What the person signed in has asked to be mailed. Each person keeps their own and sees no one else's.</summary>
public interface IMyMailAppService : IApplicationService
{
    Task<MyMailDto> GetAsync();

    Task<ScheduledMailDto> CreateAsync(SaveScheduledMailDto input);

    /// <summary>Changes when it goes. What is mailed stays as it was scheduled.</summary>
    Task<ScheduledMailDto> UpdateAsync(Guid id, ChangeScheduledMailDto input);

    Task DeleteAsync(Guid id);

    /// <summary>Sends it now, whatever its schedule, and says what became of it.</summary>
    Task<MailSendDto> SendNowAsync(Guid id);
}
