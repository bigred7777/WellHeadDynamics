using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading.Tasks;
using Volo.Abp.Emailing;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>Stands where the site's mail sender is, in the test host: keeps what it was asked to send and sends nothing.</summary>
public class RecordingEmailSender : IEmailSender
{
    public sealed record Kept(string To, string Subject, string Html, string Text);

    public List<Kept> Sent { get; } = new();

    /// <summary>Set to make every send fail with this.</summary>
    public Exception? Throws { get; set; }

    /// <summary>Set to hold every send until this completes, as a slow mail service would.</summary>
    public Func<Task>? Before { get; set; }

    public async Task SendAsync(MailMessage mail, bool normalize = true)
    {
        if (Before != null)
        {
            await Before();
        }

        if (Throws != null)
        {
            throw Throws;
        }

        var plain = mail.AlternateViews.FirstOrDefault(view => view.ContentType.MediaType == MediaTypeNames.Text.Plain);
        var text = "";
        if (plain != null)
        {
            plain.ContentStream.Position = 0;
            text = new StreamReader(plain.ContentStream).ReadToEnd();
        }

        lock (Sent)
        {
            Sent.Add(new Kept(mail.To.Single().Address, mail.Subject ?? "", mail.Body ?? "", text));
        }
    }

    public Task SendAsync(string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null)
    {
        var mail = new MailMessage { Subject = subject, Body = body, IsBodyHtml = isBodyHtml };
        mail.To.Add(to);
        return SendAsync(mail);
    }

    public Task SendAsync(string from, string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml);

    public Task QueueAsync(string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml);

    public Task QueueAsync(string from, string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null) =>
        SendAsync(to, subject, body, isBodyHtml);
}
