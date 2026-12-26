using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Identity;
using Volo.Abp.Validation;

namespace WellheadDynamics.WellStrap.Pages.Account;

/// <summary>
/// ABP's reset-password logic, except that a link for a user who does not
/// exist is reported as an invalid link, exactly like a bad token. The page
/// then neither shows an error screen nor reveals whether the user exists.
/// A new password set this way also ends a lock on the account.
/// </summary>
public class WellStrapResetPasswordModel : ResetPasswordModel
{
    private readonly IdentityUserManager _users;
    private readonly AccountLocks _locks;

    public WellStrapResetPasswordModel(IdentityUserManager users, AccountLocks locks)
    {
        _users = users;
        _locks = locks;
    }

    public override async Task<IActionResult> OnGetAsync()
    {
        try
        {
            return await base.OnGetAsync();
        }
        catch (EntityNotFoundException)
        {
            return InvalidLink();
        }
        catch (AbpValidationException)
        {
            return InvalidLink();
        }
    }

    public override async Task<IActionResult> OnPostAsync()
    {
        try
        {
            var result = await base.OnPostAsync();
            // A person who has just proved the mailbox is theirs and chosen a new password is not
            // kept waiting out a lock that wrong passwords put on the account.
            if (result is RedirectResult or RedirectToPageResult or LocalRedirectResult)
            {
                await EndLockAsync();
            }

            return result;
        }
        catch (EntityNotFoundException)
        {
            return InvalidLink();
        }
    }

    private async Task EndLockAsync()
    {
        var user = await _users.FindByIdAsync(UserId.ToString());
        if (user != null)
        {
            await _locks.EndAsync(user);
        }
    }

    private IActionResult InvalidLink()
    {
        ModelState.Clear();
        InvalidToken = true;
        return Page();
    }
}
