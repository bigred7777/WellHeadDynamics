using System;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Volo.Abp.Account.Emailing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Emailing;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Sends the forgotten-password message in place of the framework's own: WellStrap's words, in
/// both forms, with the link at the user's own address.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IAccountEmailer))]
public class WellStrapAccountEmailer : IAccountEmailer, ITransientDependency
{
    private readonly IEmailSender _sender;
    private readonly ICurrentTenant _currentTenant;
    private readonly IConfiguration _configuration;

    public WellStrapAccountEmailer(IEmailSender sender, ICurrentTenant currentTenant, IConfiguration configuration)
    {
        _sender = sender;
        _currentTenant = currentTenant;
        _configuration = configuration;
    }

    public virtual async Task SendPasswordResetLinkAsync(
        IdentityUser user, string resetToken, string appName, string? returnUrl = null, string? returnUrlHash = null)
    {
        var tenant = _currentTenant.IsAvailable ? _currentTenant.Name : null;
        var link = ResetLink.For(
            _configuration["App:SelfUrl"] ?? "", _configuration["App:TenantDomainFormat"], tenant,
            user.Id, resetToken, returnUrl, returnUrlHash);

        await _sender.SendAsync(AsMail(user.Email, PasswordMessage.Compose(user.UserName, tenant ?? PasswordMessage.HostSide, link)));
    }

    /// <summary>A message in both forms, as the framework's sender takes one.</summary>
    public static MailMessage AsMail(string to, ComposedMessage message)
    {
        var mail = new MailMessage { Subject = message.Subject, Body = message.Html, IsBodyHtml = true };
        mail.To.Add(to);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.Text, null, MediaTypeNames.Text.Plain));
        return mail;
    }
}
