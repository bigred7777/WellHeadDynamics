using System;
using System.Net.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Picks the site's way of sending mail from its settings. This is the one place a provider is
/// chosen: a new one is added here.
/// </summary>
public class MailProviders : ISingletonDependency
{
    // One client for the life of the site. Connections are renewed so a change of the service's
    // address is noticed.
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

    private readonly IConfiguration _configuration;
    private readonly ILogger<MailProviders> _log;

    public MailProviders(IConfiguration configuration, ILogger<MailProviders> log)
    {
        _configuration = configuration;
        _log = log;
    }

    /// <summary>The settings as they are now.</summary>
    public virtual EmailSettings Settings => EmailSettings.From(_configuration);

    /// <summary>The provider in use, or null when the site sends no mail.</summary>
    public virtual IMailProvider? Current => For(Settings, Http, _log);

    public static IMailProvider? For(EmailSettings settings, HttpClient http, ILogger log) => settings.Provider switch
    {
        EmailProvider.SendGrid => new SendGridMail(settings, http),
        EmailProvider.Smtp => new SmtpMail(settings),
        EmailProvider.Log => new LogMail(log),
        _ => null
    };
}
