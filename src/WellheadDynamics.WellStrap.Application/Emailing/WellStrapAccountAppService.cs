using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.Account;
using Volo.Abp.Account.Emailing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// The framework's account service, except in how it answers a request for a forgotten-password
/// link. The framework refuses an address it does not know, which tells a stranger who has an
/// account, and passes a failure to send back to whoever asked. Here the answer is the same
/// whatever happened: nothing. This is the one place that is decided, so the sign-in page and the
/// API behind it cannot differ.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IAccountAppService), typeof(AccountAppService), typeof(WellStrapAccountAppService))]
public class WellStrapAccountAppService : AccountAppService
{
    private readonly MailProviders _providers;

    public WellStrapAccountAppService(
        IdentityUserManager userManager,
        IIdentityRoleRepository roleRepository,
        IAccountEmailer accountEmailer,
        IdentitySecurityLogManager identitySecurityLogManager,
        IOptions<IdentityOptions> identityOptions,
        MailProviders providers)
        : base(userManager, roleRepository, accountEmailer, identitySecurityLogManager, identityOptions)
    {
        _providers = providers;
    }

    public override async Task SendPasswordResetCodeAsync(SendPasswordResetCodeDto input)
    {
        var email = input.Email?.Trim();
        if (string.IsNullOrEmpty(email))
        {
            return;
        }

        if (_providers.Current == null)
        {
            // Nothing to send with. The sign-in page does not offer this then; asked anyway, nothing is made.
            Logger.LogWarning("A forgotten-password link was asked for and not sent: no way of sending mail is set up (Email:Provider).");
            return;
        }

        var user = await UserManager.FindByEmailAsync(email);
        if (user == null)
        {
            Logger.LogInformation("A forgotten-password link was asked for an address with no account here.");
            return;
        }

        try
        {
            input.Email = email;
            await base.SendPasswordResetCodeAsync(input);
        }
        catch (MailNotSentException notSent)
        {
            // The address and what the service or server answered. Never the message or its link.
            Logger.LogError("A forgotten-password message for {Email} was not sent ({Kind}): {Said}", email, notSent.Kind, notSent.Said);
        }
        catch (Exception refused) when (refused is Volo.Abp.UserFriendlyException or Volo.Abp.BusinessException)
        {
            // An account that may not do this (one signed in through another service, say).
            Logger.LogInformation("A forgotten-password link was asked for an account that cannot be sent one ({Reason}).", refused.GetType().Name);
        }
        catch (Exception broke)
        {
            Logger.LogError(broke, "A forgotten-password message for {Email} was not sent.", email);
        }
    }
}
