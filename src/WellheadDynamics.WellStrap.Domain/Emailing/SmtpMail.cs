using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>Sends through any mail server.</summary>
public sealed class SmtpMail : IMailProvider
{
    private readonly EmailSettings _settings;

    public SmtpMail(EmailSettings settings) => _settings = settings;

    public string Name => nameof(EmailProvider.Smtp);

    /// <summary>How long the server is given, from connecting to the message being taken.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>What security is used with these settings: Auto is the usual choice for the port.</summary>
    public static EmailSecurity SecurityInEffect(SmtpSettings smtp) =>
        smtp.Security != EmailSecurity.Auto ? smtp.Security : smtp.Port == 465 ? EmailSecurity.SslOnConnect : EmailSecurity.StartTls;

    public async Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default)
    {
        var smtp = _settings.Smtp;
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.FromName, _settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(mail.To));
        message.Subject = mail.Subject;
        message.Body = new BodyBuilder { TextBody = mail.Text, HtmlBody = mail.Html }.ToMessageBody();

        var options = smtp.Security switch
        {
            EmailSecurity.StartTls => SecureSocketOptions.StartTls,
            EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            EmailSecurity.None => SecureSocketOptions.None,
            _ => smtp.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable
        };

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        patience.CancelAfter(Patience);
        using var client = new SmtpClient { Timeout = (int)Patience.TotalMilliseconds };

        try
        {
            await client.ConnectAsync(smtp.Host, smtp.Port, options, patience.Token);
            if (!string.IsNullOrEmpty(smtp.UserName))
            {
                await client.AuthenticateAsync(smtp.UserName, smtp.Password ?? "", patience.Token);
            }

            await client.SendAsync(new MailKit.SendRequest(message), patience.Token);
            await client.DisconnectAsync(true, patience.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw TookTooLong();
        }
        catch (TimeoutException)
        {
            throw TookTooLong();
        }
        catch (AuthenticationException refused)
        {
            throw new MailNotSentException(MailFaultKind.KeyOrSignInRefused, Clean(refused.Message));
        }
        catch (SmtpCommandException refused)
        {
            var kind = refused.ErrorCode switch
            {
                SmtpErrorCode.SenderNotAccepted => MailFaultKind.FromRefused,
                SmtpErrorCode.RecipientNotAccepted => MailFaultKind.RecipientRefused,
                _ => refused.StatusCode == SmtpStatusCode.AuthenticationRequired ? MailFaultKind.KeyOrSignInRefused : MailFaultKind.Other
            };
            throw new MailNotSentException(kind, Clean($"{(int)refused.StatusCode} {refused.Message}"));
        }
        catch (SocketException refused)
        {
            throw new MailNotSentException(MailFaultKind.CouldNotReach, Clean(refused.Message));
        }
        catch (IOException refused)
        {
            throw refused.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut }
                ? TookTooLong()
                : new MailNotSentException(MailFaultKind.CouldNotReach, Clean(refused.Message));
        }
        catch (Exception refused) when (refused is SmtpProtocolException or SslHandshakeException or MailKit.ServiceNotConnectedException or MailKit.ProtocolException)
        {
            throw new MailNotSentException(MailFaultKind.Other, Clean(refused.Message));
        }
    }

    private MailNotSentException TookTooLong() =>
        new(MailFaultKind.TookTooLong, $"The mail server did not finish within {Patience.TotalSeconds:0} seconds.");

    /// <summary>One line, and never the password whatever the server echoed.</summary>
    private string Clean(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var password = _settings.Smtp.Password;
        if (!string.IsNullOrEmpty(password))
        {
            line = line.Replace(password, "(the password)");
        }

        return line.Length > 240 ? line[..240].TrimEnd() + "…" : line;
    }
}
