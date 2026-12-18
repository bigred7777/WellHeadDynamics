using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// For whoever may manage tenants, on the host side only. It shows what the site was given and
/// changes nothing; the settings are in the site's settings file. A test message can go only to
/// the caller's own address.
/// </summary>
[Authorize(WellStrapPermissions.Tenants.Default)]
public class EmailAppService : WellStrapAppService, IEmailAppService
{
    private readonly MailProviders _providers;
    private readonly IConfiguration _configuration;

    public EmailAppService(MailProviders providers, IConfiguration configuration)
    {
        _providers = providers;
        _configuration = configuration;
    }

    public virtual Task<EmailStatusDto> GetAsync()
    {
        HostSideOnly();
        var settings = _providers.Settings;
        var status = new EmailStatusDto { IsSetUp = settings.IsSetUp, YourAddress = YourAddress() };
        if (!settings.IsSetUp)
        {
            return Task.FromResult(status);
        }

        status.Provider = settings.Provider.ToString();
        if (settings.Provider == EmailProvider.Log)
        {
            return Task.FromResult(status);
        }

        status.From = $"{settings.FromName} <{settings.FromAddress}>";
        if (settings.Provider == EmailProvider.SendGrid)
        {
            status.HasKey = !string.IsNullOrEmpty(settings.SendGrid.ApiKey);
        }
        else
        {
            status.Server = settings.Smtp.Host;
            status.Port = settings.Smtp.Port;
            status.Security = SmtpMail.SecurityInEffect(settings.Smtp).ToString();
            status.UserName = settings.Smtp.UserName;
            status.HasPassword = !string.IsNullOrEmpty(settings.Smtp.Password);
            status.SendsPasswordInTheClear = settings.SendsPasswordInTheClear;
        }

        return Task.FromResult(status);
    }

    public virtual async Task<EmailTestResultDto> SendTestAsync()
    {
        HostSideOnly();
        var provider = _providers.Current ?? throw new BusinessException("WellStrap:Email:NotSetUp");
        var to = YourAddress() ?? throw new BusinessException("WellStrap:Email:NoAddressOfYourOwn");

        var message = PasswordMessage.Test(_configuration["App:SelfUrl"]?.Trim().TrimEnd('/') ?? "this site");
        try
        {
            await provider.SendAsync(new OutgoingMail(to, message.Subject, message.Html, message.Text));
            return new EmailTestResultDto { Sent = true, To = to };
        }
        catch (MailNotSentException notSent)
        {
            Logger.LogWarning("A test message for {To} was not sent ({Kind}): {Said}", to, notSent.Kind, notSent.Said);
            return new EmailTestResultDto { Sent = false, To = to, Kind = notSent.Kind.ToString(), Said = notSent.Said };
        }
    }

    private void HostSideOnly()
    {
        if (CurrentTenant.Id != null)
        {
            throw new BusinessException("WellStrap:Email:HostSideOnly");
        }
    }

    private string? YourAddress()
    {
        var address = CurrentUser.Email?.Trim();
        return string.IsNullOrEmpty(address) ? null : address;
    }
}
