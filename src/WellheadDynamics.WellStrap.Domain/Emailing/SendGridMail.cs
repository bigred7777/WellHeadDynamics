using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Sends through the mail service's web API: one HTTPS request for one message, with the key as a
/// bearer token. Written from the service's published reference for its mail-send request.
/// Click and open tracking are turned off in every request, so a link arrives as it was written
/// and nothing reports whether the message was opened.
/// </summary>
public sealed class SendGridMail : IMailProvider
{
    private readonly EmailSettings _settings;
    private readonly HttpClient _http;

    public SendGridMail(EmailSettings settings, HttpClient http)
    {
        _settings = settings;
        _http = http;
    }

    public string Name => nameof(EmailProvider.SendGrid);

    /// <summary>How long the service is given to answer.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(20);

    public async Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default)
    {
        var body = JsonSerializer.Serialize(new
        {
            personalizations = new[] { new { to = new[] { new { email = mail.To } } } },
            from = new { email = _settings.FromAddress, name = _settings.FromName },
            subject = mail.Subject,
            // The service wants the plain form first.
            content = new[] { new { type = "text/plain", value = mail.Text }, new { type = "text/html", value = mail.Html } },
            tracking_settings = new { click_tracking = new { enable = false, enable_text = false }, open_tracking = new { enable = false } }
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_settings.SendGrid.Endpoint}/v3/mail/send")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.SendGrid.ApiKey);

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        patience.CancelAfter(Patience);

        HttpStatusCode status;
        string answer;
        try
        {
            using var response = await _http.SendAsync(request, patience.Token);
            status = response.StatusCode;
            answer = await response.Content.ReadAsStringAsync(patience.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MailNotSentException(MailFaultKind.TookTooLong, $"The mail service did not answer within {Patience.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException refused)
        {
            // The fault's own words name the address tried and never the key, which travels in a header.
            throw new MailNotSentException(MailFaultKind.CouldNotReach, Clean(refused.Message));
        }

        if (status == HttpStatusCode.Accepted || status == HttpStatusCode.OK)
        {
            return;
        }

        var (sentence, field) = FirstError(answer);
        var said = Clean($"{(int)status} {sentence}");
        throw new MailNotSentException(KindOf(status, sentence, field), said);
    }

    private static MailFaultKind KindOf(HttpStatusCode status, string sentence, string? field)
    {
        var aboutFrom = sentence.Contains("from address", StringComparison.OrdinalIgnoreCase)
                        || sentence.Contains("sender identity", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(field, "from", StringComparison.OrdinalIgnoreCase)
                        || field?.StartsWith("from.", StringComparison.OrdinalIgnoreCase) == true;
        if (aboutFrom)
        {
            return MailFaultKind.FromRefused;
        }

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return MailFaultKind.KeyOrSignInRefused;
        }

        if (status == HttpStatusCode.BadRequest && field?.Contains(".to.", StringComparison.OrdinalIgnoreCase) == true)
        {
            return MailFaultKind.RecipientRefused;
        }

        return MailFaultKind.Other;
    }

    /// <summary>The first error's sentence and field. An answer that is not the expected JSON is given as it came.</summary>
    private static (string Sentence, string? Field) FirstError(string answer)
    {
        try
        {
            using var json = JsonDocument.Parse(answer);
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Array)
            {
                var first = errors.EnumerateArray().FirstOrDefault();
                if (first.ValueKind == JsonValueKind.Object
                    && first.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                {
                    var field = first.TryGetProperty("field", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
                    return (message.GetString() ?? "", field);
                }
            }
        }
        catch (JsonException)
        {
            // Something in between answered, not the service. What it sent is shown, trimmed.
        }

        return (Regex.Replace(answer, "<[^>]*>", " "), null);
    }

    /// <summary>One line, no longer than is useful, and never the key whatever the answer echoed.</summary>
    private string Clean(string text)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim();
        var key = _settings.SendGrid.ApiKey;
        if (!string.IsNullOrEmpty(key))
        {
            line = line.Replace(key, "(the key)");
        }

        return line.Length > 240 ? line[..240].TrimEnd() + "…" : line;
    }
}
