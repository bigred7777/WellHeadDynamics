using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace WellheadDynamics.WellStrap.Identity;

/// <summary>Ends the lock that wrong passwords put on an account, and forgets the wrong tries. It changes nothing else.</summary>
public class AccountLocks : DomainService
{
    private readonly IdentityUserManager _users;

    public AccountLocks(IdentityUserManager users) => _users = users;

    /// <summary>True while the account is locked.</summary>
    public static bool IsLocked(Volo.Abp.Identity.IdentityUser user, DateTimeOffset now) => user.LockoutEnd != null && user.LockoutEnd > now;

    public virtual async Task EndAsync(Volo.Abp.Identity.IdentityUser user)
    {
        if (user.LockoutEnd != null)
        {
            (await _users.SetLockoutEndDateAsync(user, null)).CheckErrors();
        }

        if (user.AccessFailedCount != 0)
        {
            (await _users.ResetAccessFailedCountAsync(user)).CheckErrors();
        }
    }
}
