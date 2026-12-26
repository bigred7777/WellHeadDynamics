using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Identity;

/// <summary>An account locked by wrong passwords, and until when.</summary>
public class UserLockDto
{
    public Guid UserId { get; set; }

    /// <summary>"Locked until 9:47 AM", by the organization's clock; with the day when that is not today.</summary>
    public string UntilText { get; set; } = "";
}

/// <summary>
/// The locks that wrong passwords have put on accounts: which accounts of this tenant (or, on the
/// host side, of the host) are locked at this moment, and ending one.
/// </summary>
public interface IUserLocksAppService : IApplicationService
{
    Task<List<UserLockDto>> GetListAsync();

    /// <summary>Ends the lock and forgets the wrong tries. The password and everything else stay as they were.</summary>
    Task UnlockAsync(Guid id);
}
