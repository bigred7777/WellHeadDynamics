using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp.Account.Web;
using Volo.Abp.Account.Web.Pages.Account;
using Volo.Abp.Identity.Settings;
using Volo.Abp.Settings;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Localization;

namespace WellheadDynamics.WellStrap.Pages.Account;

/// <summary>
/// The framework's sign-in, except for what it says when it refuses. A wrong password, a name
/// nobody has, a locked account and one that has been switched off are all answered with the same
/// sentence, so the page cannot be used to find out which accounts exist or what state they are in.
/// The sentence still tells an honest person what they need: after so many wrong tries, wait.
/// </summary>
public class WellStrapLoginModel : LoginModel
{
    private readonly IStringLocalizer<WellStrapResource> _words;

    public WellStrapLoginModel(
        IAuthenticationSchemeProvider schemeProvider,
        IOptions<AbpAccountOptions> accountOptions,
        IOptions<IdentityOptions> identityOptions,
        Volo.Abp.Identity.IdentityDynamicClaimsPrincipalContributorCache identityDynamicClaimsPrincipalContributorCache,
        Microsoft.AspNetCore.Hosting.IWebHostEnvironment webHostEnvironment,
        IStringLocalizer<WellStrapResource> words)
        : base(schemeProvider, accountOptions, identityOptions, identityDynamicClaimsPrincipalContributorCache, webHostEnvironment)
    {
        _words = words;
    }

    public override async Task<IActionResult> OnPostAsync(string action)
    {
        var result = await base.OnPostAsync(action);
        if (result is PageResult && Alerts.Any())
        {
            // Whatever the framework was about to say, and however it was going to colour it.
            Alerts.Clear();
            Alerts.Danger(await RefusedAsync());
        }

        return result;
    }

    private async Task<string> RefusedAsync()
    {
        var tries = await SettingProvider.GetAsync(IdentitySettingNames.Lockout.MaxFailedAccessAttempts, SignInLockConsts.MaxWrongTries);
        var seconds = await SettingProvider.GetAsync(IdentitySettingNames.Lockout.LockoutDuration, SignInLockConsts.LockSeconds);
        var minutes = Math.Max(1, (int)Math.Ceiling(seconds / 60.0));
        return _words[minutes == 1 ? "SignIn:RefusedOneMinute" : "SignIn:Refused", tries, minutes];
    }
}
