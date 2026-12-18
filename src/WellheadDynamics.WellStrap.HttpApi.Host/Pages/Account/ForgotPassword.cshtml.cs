using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Account;
using Volo.Abp.Account.Web.Pages.Account;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Pages.Account;

/// <summary>
/// Asking for a forgotten-password link. Whatever happens (no such account, a message sent, a
/// message that could not be sent) the person is taken to the same page saying the same thing, so
/// the page cannot be used to find out who has an account. A failure to send goes in the log.
/// With no way of sending mail there is no form, and nothing is tried.
/// </summary>
public class WellStrapForgotPasswordModel : ForgotPasswordModel
{
    private readonly IConfiguration _configuration;

    public WellStrapForgotPasswordModel(IConfiguration configuration) => _configuration = configuration;

    public bool MailIsSetUp => EmailSettings.From(_configuration).IsSetUp;

    public override async Task<IActionResult> OnPostAsync()
    {
        if (!MailIsSetUp)
        {
            ModelState.Clear();
            return Page();
        }

        var email = Email?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
            try
            {
                await AccountAppService.SendPasswordResetCodeAsync(new SendPasswordResetCodeDto
                {
                    Email = email, AppName = "MVC", ReturnUrl = ReturnUrl, ReturnUrlHash = ReturnUrlHash
                });
            }
            catch (MailNotSentException notSent)
            {
                // The address and what the service or server said. Never the message or its link.
                Logger.LogError("A forgotten-password message for {Email} was not sent ({Kind}): {Said}", email, notSent.Kind, notSent.Said);
            }
            catch (Exception refused) when (refused is Volo.Abp.UserFriendlyException or Volo.Abp.BusinessException or Volo.Abp.Domain.Entities.EntityNotFoundException or Volo.Abp.Validation.AbpValidationException)
            {
                // No account with that address, or one that may not do this. Not said to the person asking.
                Logger.LogInformation("A forgotten-password link was asked for an address that could not be sent one ({Reason}).", refused.GetType().Name);
            }
            catch (Exception broke)
            {
                Logger.LogError(broke, "A forgotten-password message for {Email} was not sent.", email);
            }
        }

        return RedirectToPage("./PasswordResetLinkSent", new { returnUrl = ReturnUrl, returnUrlHash = ReturnUrlHash });
    }
}
