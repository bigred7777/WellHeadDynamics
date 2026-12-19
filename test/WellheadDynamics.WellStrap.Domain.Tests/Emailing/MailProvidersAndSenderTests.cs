using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shouldly;
using WellheadDynamics.WellStrap.Settings;
using Xunit;

namespace WellheadDynamics.WellStrap.Emailing;

public class MailProvidersTests
{
    private static EmailSettings With(EmailProvider provider) =>
        new(provider, "no-reply@example.com", "WellStrap", new SendGridSettings("k", SendGridSettings.DefaultEndpoint), new SmtpSettings("smtp.example.com", 587, EmailSecurity.Auto, null, null));

    [Fact]
    public void The_setting_picks_the_provider()
    {
        using var http = new HttpClient();
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        MailProviders.For(With(EmailProvider.SendGrid), http, log).ShouldBeOfType<SendGridMail>().Name.ShouldBe("SendGrid");
        MailProviders.For(With(EmailProvider.Smtp), http, log).ShouldBeOfType<SmtpMail>().Name.ShouldBe("Smtp");
        MailProviders.For(With(EmailProvider.Log), http, log).ShouldBeOfType<LogMail>().Name.ShouldBe("Log");
        MailProviders.For(With(EmailProvider.None), http, log).ShouldBeNull();
    }

    [Fact]
    public void It_is_read_from_the_sites_settings()
    {
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger<MailProviders>.Instance;
        var providers = new MailProviders(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Provider"] = "smtp", ["Email:FromAddress"] = "no-reply@example.com", ["Email:Smtp:Host"] = "smtp.example.com"
        }).Build(), log);

        providers.Current.ShouldBeOfType<SmtpMail>();
        new MailProviders(new ConfigurationBuilder().Build(), log).Current.ShouldBeNull();
    }

    [Fact]
    public async Task The_development_provider_writes_the_whole_message_to_the_log()
    {
        var written = new List<string>();
        var provider = new LogMail(new Collecting(written));

        await provider.SendAsync(new OutgoingMail("r.castillo@caprock.example", "Choose a new password", "<p>html</p>", "Open this: https://caprock.dev.localhost/x?token=1"));

        var line = written.ShouldHaveSingleItem();
        line.ShouldContain("r.castillo@caprock.example");
        line.ShouldContain("Choose a new password");
        line.ShouldContain("https://caprock.dev.localhost/x?token=1");
    }

    private sealed class Collecting(List<string> written) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            written.Add(formatter(state, exception));
    }
}

/// <summary>
/// The site's one sender: through the provider in use, or nothing. With nothing, a developer finds
/// the message in the log; anywhere else the log holds only that a message was not sent.
/// </summary>
public class WellStrapEmailSenderTests
{
    private sealed class Recording : IMailProvider
    {
        public List<OutgoingMail> Sent { get; } = new();
        public Exception? Throws { get; set; }
        public string Name => "Recording";

        public Task SendAsync(OutgoingMail mail, CancellationToken cancellationToken = default)
        {
            if (Throws != null)
            {
                throw Throws;
            }

            Sent.Add(mail);
            return Task.CompletedTask;
        }
    }

    private sealed class Providers(IMailProvider? current)
        : MailProviders(new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<MailProviders>.Instance)
    {
        public override IMailProvider? Current => current;
    }

    private sealed class Lines : ILogger<WellStrapEmailSender>
    {
        public List<string> Written { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Add(formatter(state, exception));
    }

    private const string Link = "https://caprock.app.example.test/Account/ResetPassword?userId=1&resetToken=secret-token";

    private static MailMessage TwoForms()
    {
        var mail = new MailMessage { Subject = "Choose a new password", Body = $"<p>Open <a href=\"{Link}\">this</a></p>", IsBodyHtml = true };
        mail.To.Add("r.castillo@caprock.example");
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString($"Open this: {Link}", null, MediaTypeNames.Text.Plain));
        return mail;
    }

    [Fact]
    public async Task A_message_reaches_the_provider_in_both_its_forms()
    {
        var provider = new Recording();
        await new WellStrapEmailSender(new Providers(provider), new Lines()).SendAsync(TwoForms());

        var sent = provider.Sent.ShouldHaveSingleItem();
        sent.To.ShouldBe("r.castillo@caprock.example");
        sent.Subject.ShouldBe("Choose a new password");
        sent.Html.ShouldBe($"<p>Open <a href=\"{Link}\">this</a></p>");
        sent.Text.ShouldBe($"Open this: {Link}");
    }

    [Fact]
    public async Task A_message_given_only_as_html_gets_a_plain_form_made_from_it()
    {
        var provider = new Recording();
        var sender = new WellStrapEmailSender(new Providers(provider), new Lines());

        await sender.SendAsync("a@example.com", "Hello", "<p>One &amp; two</p><p>Three<br>four</p>");
        await sender.SendAsync("a@example.com", "Hello", "Plain <text>", isBodyHtml: false);

        provider.Sent[0].Text.ShouldBe("One & two\nThree\nfour");
        provider.Sent[1].Text.ShouldBe("Plain <text>");
        provider.Sent[1].Html.ShouldBe("Plain &lt;text&gt;");
    }

    [Fact]
    public async Task With_no_provider_nothing_is_sent_and_the_log_holds_no_part_of_the_message()
    {
        var log = new Lines();
        await new WellStrapEmailSender(new Providers(null), log).SendAsync(TwoForms());

        var line = log.Written.ShouldHaveSingleItem();
        line.ShouldContain("r.castillo@caprock.example");
        line.ShouldContain("Email:Provider");
        line.ShouldNotContain("secret-token");
        line.ShouldNotContain("ResetPassword");
        line.ShouldNotContain("Choose a new password");
    }

    [Fact]
    public async Task What_the_provider_said_passes_through_unchanged()
    {
        var refused = new MailNotSentException(MailFaultKind.KeyOrSignInRefused, "401 no");
        var sender = new WellStrapEmailSender(new Providers(new Recording { Throws = refused }), new Lines());

        (await Should.ThrowAsync<MailNotSentException>(() => sender.SendAsync(TwoForms()))).ShouldBeSameAs(refused);
    }
}
