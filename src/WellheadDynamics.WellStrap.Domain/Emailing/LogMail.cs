using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// For a developer's machine: sends nothing and writes the message to the site's log, so a link
/// in it can be followed with no mail service at all. The site will not start with this provider
/// outside development (see <see cref="EmailSettings.Problems"/>): a log is no place for a
/// password link.
/// </summary>
public sealed class LogMail : IMailProvider
{
    private readonly ILogger _log;

    public LogMail(ILogger log) => _log = log;

    public string Name => nameof(EmailProvider.Log);

    public Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default)
    {
        _log.LogWarning(
            "Mail is written here and not sent (Email:Provider is Log). To {To}, subject {Subject}:{NewLine}{Text}",
            mail.To, mail.Subject, Environment.NewLine, mail.Text);
        return Task.CompletedTask;
    }
}
