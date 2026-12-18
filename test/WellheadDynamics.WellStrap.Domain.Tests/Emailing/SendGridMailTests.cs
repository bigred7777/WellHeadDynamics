using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Settings;
using Xunit;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// Sending through the mail service's web API, against a stand-in for the service. What the
/// service really answers is not proved here; these hold the provider to the service's published
/// reference.
/// </summary>
public class SendGridMailTests
{
    private const string Key = "SG.a-key-made-up-for-this-test";
    private static readonly OutgoingMail Mail = new("r.castillo@caprock.example", "Choose a new password", "<p>Hello <b>there</b></p>", "Hello there");

    private readonly StandInMailService _service = new();

    private SendGridMail Provider(string endpoint = SendGridSettings.DefaultEndpoint, double patienceSeconds = 20) =>
        new(new EmailSettings(EmailProvider.SendGrid, "no-reply@example.com", "WellStrap", new SendGridSettings(Key, endpoint), new SmtpSettings(null, 587, EmailSecurity.Auto, null, null)),
            new HttpClient(_service)) { Patience = TimeSpan.FromSeconds(patienceSeconds) };

    private async Task<MailNotSentException> NotSentAsync(Func<HttpResponseMessage> answer)
    {
        _service.Answer = answer;
        return await Should.ThrowAsync<MailNotSentException>(() => Provider().SendAsync(Mail));
    }

    [Fact]
    public async Task The_request_is_what_the_service_asks_for()
    {
        await Provider().SendAsync(Mail);

        var request = _service.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Address.ShouldBe("https://api.sendgrid.com/v3/mail/send");
        request.Authorization.ShouldBe($"Bearer {Key}");
        request.ContentType.ShouldBe("application/json");

        using var json = JsonDocument.Parse(request.Body);
        var root = json.RootElement;
        var personalization = root.GetProperty("personalizations").EnumerateArray().ShouldHaveSingleItem();
        personalization.GetProperty("to").EnumerateArray().ShouldHaveSingleItem().GetProperty("email").GetString().ShouldBe("r.castillo@caprock.example");
        root.GetProperty("from").GetProperty("email").GetString().ShouldBe("no-reply@example.com");
        root.GetProperty("from").GetProperty("name").GetString().ShouldBe("WellStrap");
        root.GetProperty("subject").GetString().ShouldBe("Choose a new password");

        var content = root.GetProperty("content");
        content.GetArrayLength().ShouldBe(2);
        content[0].GetProperty("type").GetString().ShouldBe("text/plain");
        content[0].GetProperty("value").GetString().ShouldBe("Hello there");
        content[1].GetProperty("type").GetString().ShouldBe("text/html");
        content[1].GetProperty("value").GetString().ShouldBe("<p>Hello <b>there</b></p>");
    }

    /// <summary>The service can rewrite links to count clicks. A password link must arrive as written.</summary>
    [Fact]
    public async Task Tracking_is_turned_off_in_every_request()
    {
        await Provider().SendAsync(Mail);

        using var json = JsonDocument.Parse(_service.Requests[0].Body);
        var tracking = json.RootElement.GetProperty("tracking_settings");
        tracking.GetProperty("click_tracking").GetProperty("enable").GetBoolean().ShouldBeFalse();
        tracking.GetProperty("click_tracking").GetProperty("enable_text").GetBoolean().ShouldBeFalse();
        tracking.GetProperty("open_tracking").GetProperty("enable").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Another_endpoint_is_used_when_given()
    {
        await Provider("https://api.eu.example.com").SendAsync(Mail);
        _service.Requests[0].Address.ShouldBe("https://api.eu.example.com/v3/mail/send");
    }

    [Fact]
    public async Task Accepted_is_success()
    {
        _service.Answer = () => new HttpResponseMessage(HttpStatusCode.Accepted);
        await Should.NotThrowAsync(() => Provider().SendAsync(Mail));
    }

    [Fact]
    public async Task A_refused_key()
    {
        var notSent = await NotSentAsync(StandInMailService.RefusedKey);
        notSent.Kind.ShouldBe(MailFaultKind.KeyOrSignInRefused);
        notSent.Said.ShouldBe("401 The provided authorization grant is invalid, expired, or revoked");
    }

    [Fact]
    public async Task A_from_address_it_will_not_send_for()
    {
        var notSent = await NotSentAsync(StandInMailService.RefusedFrom);
        notSent.Kind.ShouldBe(MailFaultKind.FromRefused);
        notSent.Said.ShouldStartWith("403 The from address does not match a verified Sender Identity.");

        (await NotSentAsync(StandInMailService.Forbidden)).Kind.ShouldBe(MailFaultKind.KeyOrSignInRefused);
    }

    [Fact]
    public async Task A_bad_recipient()
    {
        var notSent = await NotSentAsync(StandInMailService.BadRecipient);
        notSent.Kind.ShouldBe(MailFaultKind.RecipientRefused);
        notSent.Said.ShouldBe("400 Does not contain a valid address.");
    }

    [Fact]
    public async Task An_answer_that_is_not_the_expected_json()
    {
        var notSent = await NotSentAsync(StandInMailService.SomethingInBetween);
        notSent.Kind.ShouldBe(MailFaultKind.Other);
        notSent.Said.ShouldStartWith("502 502 Bad Gateway Bad Gateway");
        notSent.Said.ShouldNotContain("<");
        notSent.Said.Length.ShouldBeLessThanOrEqualTo(241);

        (await NotSentAsync(StandInMailService.Json(HttpStatusCode.InternalServerError, "{\"unexpected\":true}"))).Kind.ShouldBe(MailFaultKind.Other);
        (await NotSentAsync(StandInMailService.Json(HttpStatusCode.InternalServerError, "[]"))).Kind.ShouldBe(MailFaultKind.Other);
        (await NotSentAsync(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests))).Said.ShouldBe("429");
    }

    [Fact]
    public async Task No_answer_in_time()
    {
        _service.NeverAnswers = true;
        var watch = Stopwatch.StartNew();

        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider(patienceSeconds: 0.5).SendAsync(Mail));

        notSent.Kind.ShouldBe(MailFaultKind.TookTooLong);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task It_cannot_be_reached()
    {
        _service.Throws = new HttpRequestException("No such host is known. (api.sendgrid.com:443)");
        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider().SendAsync(Mail));
        notSent.Kind.ShouldBe(MailFaultKind.CouldNotReach);
        notSent.Said.ShouldContain("No such host is known");
    }

    [Fact]
    public async Task The_key_is_in_no_fault()
    {
        // Even when what answered sends the key back.
        var echoes = StandInMailService.Json(HttpStatusCode.Unauthorized, $$"""{"errors":[{"message":"Bad key {{Key}}"}]}""");
        _service.Throws = null;
        foreach (var answer in new[] { StandInMailService.RefusedKey, StandInMailService.RefusedFrom, StandInMailService.SomethingInBetween, echoes })
        {
            var notSent = await NotSentAsync(answer);
            notSent.Said.ShouldNotContain(Key);
            notSent.Message.ShouldNotContain(Key);
            notSent.ToString().ShouldNotContain(Key);
        }

        _service.Throws = new HttpRequestException($"Failed with Bearer {Key}");
        var unreachable = await Should.ThrowAsync<MailNotSentException>(() => Provider().SendAsync(Mail));
        unreachable.ToString().ShouldNotContain(Key);
    }

    [Fact]
    public async Task The_caller_stopping_is_not_called_taking_too_long()
    {
        _service.NeverAnswers = true;
        using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Should.ThrowAsync<OperationCanceledException>(() => Provider().SendAsync(Mail, stop.Token));
    }
}
