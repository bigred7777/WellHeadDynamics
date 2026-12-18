using System;
using System.Collections.Generic;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.Settings;

/// <summary>What mail is sent through. None means the site sends no mail.</summary>
public enum EmailProvider
{
    None,

    /// <summary>The mail service's web API, with a key.</summary>
    SendGrid,

    /// <summary>Any mail server.</summary>
    Smtp,

    /// <summary>Nothing is sent: the message is written to the site's log. For a developer's machine only.</summary>
    Log
}

public enum EmailSecurity
{
    /// <summary>The usual choice for the port.</summary>
    Auto,
    StartTls,
    SslOnConnect,
    None
}

public sealed record SendGridSettings(string? ApiKey, string Endpoint)
{
    public const string DefaultEndpoint = "https://api.sendgrid.com";
}

public sealed record SmtpSettings(string? Host, int Port, EmailSecurity Security, string? UserName, string? Password)
{
    public const int DefaultPort = 587;
}

/// <summary>
/// How the site sends mail, read from its settings. Mail is set up when a provider is named (on a
/// developer's machine that is Log, which sends nothing and writes the message to the log); the
/// from line is the site's whichever provider that is. No provider at all is not a fault: the site
/// then sends nothing and says so. A provider half given is one, and stops the site starting
/// outside development (see <see cref="ProductionSettings"/>).
/// </summary>
public sealed record EmailSettings(EmailProvider Provider, string? FromAddress, string FromName, SendGridSettings SendGrid, SmtpSettings Smtp)
{
    public const string ProviderSetting = "Email:Provider";
    public const string FromAddressSetting = "Email:FromAddress";
    public const string FromNameSetting = "Email:FromName";
    public const string SendGridApiKey = "Email:SendGrid:ApiKey";
    public const string SendGridEndpoint = "Email:SendGrid:Endpoint";
    public const string SmtpHost = "Email:Smtp:Host";
    public const string SmtpPort = "Email:Smtp:Port";
    public const string SmtpSecurity = "Email:Smtp:Security";
    public const string SmtpUserName = "Email:Smtp:UserName";
    public const string SmtpPassword = "Email:Smtp:Password";

    public const string DefaultFromName = "WellStrap";

    public bool IsSetUp => Provider != EmailProvider.None;

    /// <summary>A mail server told to use no security and given a user name is sent the password unprotected.</summary>
    public bool SendsPasswordInTheClear =>
        Provider == EmailProvider.Smtp && Smtp.Security == EmailSecurity.None && !string.IsNullOrEmpty(Smtp.UserName);

    /// <summary>Never refuses: anything that cannot be read becomes its default. <see cref="Problems"/> says what was wrong.</summary>
    public static EmailSettings From(IConfiguration configuration)
    {
        TryProvider(Text(configuration, ProviderSetting), out var provider);
        TryPort(Text(configuration, SmtpPort), out var port);
        TrySecurity(Text(configuration, SmtpSecurity), out var security);

        return new EmailSettings(
            provider,
            Text(configuration, FromAddressSetting),
            Text(configuration, FromNameSetting) ?? DefaultFromName,
            new SendGridSettings(Text(configuration, SendGridApiKey), (Text(configuration, SendGridEndpoint) ?? SendGridSettings.DefaultEndpoint).TrimEnd('/')),
            new SmtpSettings(Text(configuration, SmtpHost), port, security, Text(configuration, SmtpUserName), Text(configuration, SmtpPassword)));
    }

    /// <summary>What is wrong with the mail settings, one plain sentence each. Empty when no provider is named.</summary>
    public static IReadOnlyList<string> Problems(IConfiguration configuration)
    {
        var problems = new List<string>();
        var named = Text(configuration, ProviderSetting);
        if (named == null)
        {
            return problems;
        }

        if (!TryProvider(named, out var provider))
        {
            problems.Add($"{ProviderSetting} must be SendGrid (the mail service's web API) or Smtp (a mail server). Leave it out to send no mail.");
            return problems;
        }

        if (provider == EmailProvider.Log)
        {
            // These are the problems that stop a site outside development, and this is one.
            problems.Add($"{ProviderSetting} is Log, which writes each message and its link to the site's log and is for development only. Use SendGrid or Smtp, or leave it out to send no mail.");
            return problems;
        }

        var from = Text(configuration, FromAddressSetting);
        if (from == null)
        {
            problems.Add($"{FromAddressSetting} is not set. It is the address the site's mail comes from.");
        }
        else if (!IsAnAddress(from))
        {
            problems.Add($"{FromAddressSetting} is not an email address. It is the address the site's mail comes from.");
        }

        if (provider == EmailProvider.SendGrid)
        {
            if (Text(configuration, SendGridApiKey) == null)
            {
                problems.Add($"{SendGridApiKey} is not set. It is the key the mail service gave you.");
            }

            var endpoint = Text(configuration, SendGridEndpoint);
            if (endpoint != null && (!Uri.TryCreate(endpoint, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps))
            {
                problems.Add($"{SendGridEndpoint} is not an https address. Leave it out unless the mail service gave you another address to use.");
            }
        }
        else
        {
            if (Text(configuration, SmtpHost) == null)
            {
                problems.Add($"{SmtpHost} is not set. It is the name of the mail server.");
            }

            if (!TryPort(Text(configuration, SmtpPort), out _))
            {
                problems.Add($"{SmtpPort} is not a port number. Leave it out for {SmtpSettings.DefaultPort}.");
            }

            if (!TrySecurity(Text(configuration, SmtpSecurity), out _))
            {
                problems.Add($"{SmtpSecurity} must be Auto, StartTls, SslOnConnect or None. Leave it out for Auto.");
            }

            if (Text(configuration, SmtpUserName) != null && Text(configuration, SmtpPassword) == null)
            {
                problems.Add($"{SmtpPassword} is not set, and a user name is. It is the password the site signs in to the mail server with.");
            }
        }

        return problems;
    }

    private static string? Text(IConfiguration configuration, string setting)
    {
        var value = configuration[setting]?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool TryProvider(string? word, out EmailProvider provider)
    {
        provider = EmailProvider.None;
        if (word == null)
        {
            return true;
        }

        if (string.Equals(word, nameof(EmailProvider.SendGrid), StringComparison.OrdinalIgnoreCase))
        {
            provider = EmailProvider.SendGrid;
            return true;
        }

        if (string.Equals(word, nameof(EmailProvider.Smtp), StringComparison.OrdinalIgnoreCase))
        {
            provider = EmailProvider.Smtp;
            return true;
        }

        if (string.Equals(word, nameof(EmailProvider.Log), StringComparison.OrdinalIgnoreCase))
        {
            provider = EmailProvider.Log;
            return true;
        }

        return false;
    }

    private static bool TryPort(string? text, out int port)
    {
        port = SmtpSettings.DefaultPort;
        if (text == null)
        {
            return true;
        }

        if (int.TryParse(text, out var given) && given is > 0 and <= 65535)
        {
            port = given;
            return true;
        }

        return false;
    }

    private static bool TrySecurity(string? word, out EmailSecurity security)
    {
        security = EmailSecurity.Auto;
        if (word == null)
        {
            return true;
        }

        // By name only: Enum.TryParse would also take a number.
        foreach (var known in Enum.GetValues<EmailSecurity>())
        {
            if (string.Equals(word, known.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                security = known;
                return true;
            }
        }

        return false;
    }

    private static bool IsAnAddress(string text) =>
        !text.Contains(',') && !text.Contains(' ')
        && MailAddress.TryCreate(text, out var address)
        && address.Address == text
        && address.Host.Contains('.');
}
