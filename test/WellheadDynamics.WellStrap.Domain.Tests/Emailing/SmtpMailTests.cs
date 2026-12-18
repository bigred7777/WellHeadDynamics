using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Settings;
using Xunit;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>Sending through a mail server, against a small one living inside the test.</summary>
public class SmtpMailTests : IDisposable
{
    private const string Password = "a-password-made-up-for-this-test";
    private static readonly OutgoingMail Mail = new("r.castillo@caprock.example", "Choose a new password", "<p>Hello <b>there</b></p>", "Hello there");

    private readonly FakeSmtpServer _server = new();

    public void Dispose() => _server.Dispose();

    private SmtpMail Provider(string? userName = null, string? password = null, string host = "127.0.0.1", int? port = null, double patienceSeconds = 20) =>
        new(new EmailSettings(EmailProvider.Smtp, "no-reply@example.com", "WellStrap mail",
            new SendGridSettings(null, SendGridSettings.DefaultEndpoint),
            new SmtpSettings(host, port ?? _server.Port, EmailSecurity.None, userName, password)))
        { Patience = TimeSpan.FromSeconds(patienceSeconds) };

    [Fact]
    public async Task A_message_arrives_as_sent()
    {
        await Provider().SendAsync(Mail);

        var received = _server.Messages.ShouldHaveSingleItem();
        received.From.ShouldBe("no-reply@example.com");
        received.To.ShouldBe("r.castillo@caprock.example");
        received.Data.ShouldContain("Subject: Choose a new password");
        received.Data.ShouldContain("WellStrap mail");
        received.Data.ShouldContain("text/plain");
        received.Data.ShouldContain("Hello there");
        received.Data.ShouldContain("text/html");
        received.Data.ShouldContain("<p>Hello <b>there</b></p>");
        received.Data.ShouldContain("multipart/alternative");
    }

    [Fact]
    public async Task Signs_in_when_a_user_name_is_given_and_not_otherwise()
    {
        _server.Accepts = ("mailer", Password);

        await Provider("mailer", Password).SendAsync(Mail);
        await Provider().SendAsync(Mail);

        _server.Messages.Select(message => message.SignedIn).ShouldBe(new[] { true, false });
    }

    [Fact]
    public async Task A_refused_sign_in()
    {
        _server.Accepts = ("mailer", "another password");

        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider("mailer", Password).SendAsync(Mail));

        notSent.Kind.ShouldBe(MailFaultKind.KeyOrSignInRefused);
        notSent.Said.ShouldContain("535");
        _server.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_from_address()
    {
        _server.RefusesFrom = "no-reply@example.com";

        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider().SendAsync(Mail));

        notSent.Kind.ShouldBe(MailFaultKind.FromRefused);
        notSent.Said.ShouldContain("550");
        notSent.Said.ShouldContain("Sender not allowed");
    }

    [Fact]
    public async Task A_closed_port()
    {
        int closed;
        using (var taken = new TcpListener(IPAddress.Loopback, 0))
        {
            taken.Start();
            closed = ((IPEndPoint)taken.LocalEndpoint).Port;
        }

        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider(port: closed).SendAsync(Mail));
        notSent.Kind.ShouldBe(MailFaultKind.CouldNotReach);
    }

    [Fact]
    public async Task A_name_that_does_not_exist()
    {
        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider(host: "nowhere.invalid", port: 25).SendAsync(Mail));
        notSent.Kind.ShouldBe(MailFaultKind.CouldNotReach);
    }

    [Fact]
    public async Task A_server_that_hangs()
    {
        _server.Hangs = true;
        var watch = Stopwatch.StartNew();

        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider(patienceSeconds: 1).SendAsync(Mail));

        notSent.Kind.ShouldBe(MailFaultKind.TookTooLong);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task The_password_is_in_no_fault()
    {
        _server.Accepts = ("mailer", "another password");
        var notSent = await Should.ThrowAsync<MailNotSentException>(() => Provider("mailer", Password).SendAsync(Mail));
        notSent.ToString().ShouldNotContain(Password);
    }

    [Theory]
    [InlineData(EmailSecurity.Auto, 587, EmailSecurity.StartTls)]
    [InlineData(EmailSecurity.Auto, 25, EmailSecurity.StartTls)]
    [InlineData(EmailSecurity.Auto, 465, EmailSecurity.SslOnConnect)]
    [InlineData(EmailSecurity.None, 465, EmailSecurity.None)]
    [InlineData(EmailSecurity.SslOnConnect, 587, EmailSecurity.SslOnConnect)]
    public void Auto_is_the_usual_choice_for_the_port(EmailSecurity given, int port, EmailSecurity inEffect)
    {
        SmtpMail.SecurityInEffect(new SmtpSettings("smtp.example.com", port, given, null, null)).ShouldBe(inEffect);
    }
}
