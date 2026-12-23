using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>For whoever holds Setup: the tenant's switch, and what everyone has scheduled.</summary>
public interface IScheduledMailAdminAppService : IApplicationService
{
    Task<ScheduledMailAdminDto> GetAsync();

    Task<ScheduledMailAdminDto> SetAsync(SetScheduledMailDto input);

    /// <summary>Removes one person's scheduled mail. The record of what was sent stays.</summary>
    Task StopAsync(Guid id);
}
