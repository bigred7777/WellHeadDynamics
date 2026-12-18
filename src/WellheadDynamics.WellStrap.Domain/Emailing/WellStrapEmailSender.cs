using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Emailing;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// The site's mail sender. With a provider set it sends through that. With none it sends nothing:
/// in development the message is written to the log so a developer can follow a link in it;
/// anywhere else only the fact is written, with no part of the message.
/// </summary>
public class WellStrapEmailSender : IEmailSender
{
    private readonly MailProviders _providers;
    private readonly IAbpHostEnvironment _environment;
    private readonly ILogger<WellStrapEmailSender> _log;

    public WellStrapEmailSender(MailProviders providers, IAbpHostEnvironment environment, ILogger<WellStrapEmailSender> log)
    {
        _providers = providers;
        _environment = environment;
        _log = log;
    }

    public virtual Task SendAsync(string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(new OutgoingMail(to, subject ?? "", isBodyHtml ? body ?? "" : WebUtility.HtmlEncode(body ?? ""), isBodyHtml ? TextOf(body ?? "") : body ?? ""));

    public virtual Task SendAsync(string from, string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml, additionalEmailSendingArgs);

    public virtual Task SendAsync(MailMessage mail, bool normalize = true)
    {
        var html = mail.IsBodyHtml ? mail.Body ?? "" : WebUtility.HtmlEncode(mail.Body ?? "");
        var plain = mail.AlternateViews.FirstOrDefault(view => view.ContentType.MediaType == MediaTypeNames.Text.Plain);
        string text;
        if (plain != null)
        {
            plain.ContentStream.Position = 0;
            using var reader = new StreamReader(plain.ContentStream, leaveOpen: true);
            text = reader.ReadToEnd();
        }
        else
        {
            text = mail.IsBodyHtml ? TextOf(mail.Body ?? "") : mail.Body ?? "";
        }

        return SendAsync(new OutgoingMail(mail.To.First().Address, mail.Subject ?? "", html, text));
    }

    // Nothing in the product queues mail. Sent at once, so a failure is known where it can be acted on.
    public virtual Task QueueAsync(string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml, additionalEmailSendingArgs);

    public virtual Task QueueAsync(string from, string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml, additionalEmailSendingArgs);

    /// <summary>Sends one message through the provider in use, or says that there is none.</summary>
    public virtual async Task SendAsync(OutgoingMail mail)
    {
        var provider = _providers.Current;
        if (provider != null)
        {
            await provider.SendAsync(mail);
            return;
        }

        if (string.Equals(_environment.EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase))
        {
            _log.LogWarning(
                "No way of sending mail is set up, so this message was not sent. To {To}, subject {Subject}:{NewLine}{Text}",
                mail.To, mail.Subject, Environment.NewLine, mail.Text);
        }
        else
        {
            _log.LogWarning("A message for {To} was not sent: no way of sending mail is set up (Email:Provider).", mail.To);
        }
    }

    /// <summary>A plain form of an HTML body, for a caller that gave only the one.</summary>
    public static string TextOf(string html)
    {
        var text = Regex.Replace(html, @"<(br|/p|/div|/h\d|/li)\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]*>", "");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
    }
}
