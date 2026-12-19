using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Settings;

/// <summary>
/// How mail is sent is a setting: through the owner's mail service, through a mail server, or not
/// at all. No way given is not a fault. A way half given is.
/// </summary>
public class EmailSettingsTests
{
    private const string Key = "SG.a-key-made-up-for-this-test";
    private const string Password = "a-password-made-up-for-this-test";

    private static IConfiguration Of(params (string Name, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Name, v => v.Value)).Build();

    private static (string, string?)[] SendGrid(params (string, string?)[] more) =>
        new (string, string?)[] { ("Email:Provider", "SendGrid"), ("Email:FromAddress", "no-reply@example.com"), ("Email:SendGrid:ApiKey", Key) }
            .Concat(more).GroupBy(v => v.Item1).Select(g => g.Last()).ToArray();

    private static (string, string?)[] Smtp(params (string, string?)[] more) =>
        new (string, string?)[] { ("Email:Provider", "Smtp"), ("Email:FromAddress", "no-reply@example.com"), ("Email:Smtp:Host", "smtp.example.com") }
            .Concat(more).GroupBy(v => v.Item1).Select(g => g.Last()).ToArray();

    private static IReadOnlyList<string> Problems(params (string, string?)[] values) => EmailSettings.Problems(Of(values));

    [Fact]
    public void Nothing_given_is_not_set_up_and_no_problem()
    {
        EmailSettings.From(Of()).IsSetUp.ShouldBeFalse();
        Problems().ShouldBeEmpty();

        // A provider's own settings with no provider chosen mean nothing.
        EmailSettings.From(Of(("Email:Smtp:Host", "smtp.example.com"))).IsSetUp.ShouldBeFalse();
        Problems(("Email:Smtp:Host", "smtp.example.com"), ("Email:SendGrid:ApiKey", Key)).ShouldBeEmpty();
    }

    [Fact]
    public void Each_provider_fully_given_is_set_up_and_no_problem()
    {
        Problems(SendGrid()).ShouldBeEmpty();
        Problems(Smtp()).ShouldBeEmpty();
        EmailSettings.From(Of(SendGrid())).Provider.ShouldBe(EmailProvider.SendGrid);
        EmailSettings.From(Of(Smtp())).Provider.ShouldBe(EmailProvider.Smtp);
        EmailSettings.From(Of(Smtp())).IsSetUp.ShouldBeTrue();
    }

    [Fact]
    public void The_provider_must_be_one_of_the_two()
    {
        var said = Problems(SendGrid(("Email:Provider", "Mailer"))).Single();
        said.ShouldContain("Email:Provider");
        said.ShouldContain("SendGrid");
        said.ShouldContain("Smtp");
        // An unknown word does not quietly send nothing where sending was meant.
        EmailSettings.From(Of(SendGrid(("Email:Provider", "Mailer")))).IsSetUp.ShouldBeFalse();
    }

    [Theory]
    [InlineData("sendgrid", EmailProvider.SendGrid)]
    [InlineData(" SENDGRID ", EmailProvider.SendGrid)]
    [InlineData("smtp", EmailProvider.Smtp)]
    [InlineData("SMTP", EmailProvider.Smtp)]
    public void The_provider_is_read_whatever_its_case(string word, EmailProvider provider)
    {
        EmailSettings.From(Of(("Email:Provider", word))).Provider.ShouldBe(provider);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("a@")]
    [InlineData("a@nodot")]
    [InlineData("two@example.com, three@example.com")]
    public void A_from_address_is_needed_and_must_be_an_address(string? from)
    {
        Problems(SendGrid(("Email:FromAddress", from))).Single().ShouldContain("Email:FromAddress");
        Problems(Smtp(("Email:FromAddress", from))).Single().ShouldContain("Email:FromAddress");
    }

    /// <summary>
    /// On a developer's machine the message is written to the site's log, so its link can be
    /// followed with no mail service at all. It is a provider like the others, and one the site
    /// will not start with anywhere else: a log is no place for a password link.
    /// </summary>
    [Theory]
    [InlineData("Log")]
    [InlineData("log")]
    public void Writing_to_the_log_is_a_provider_for_development_only(string word)
    {
        var settings = EmailSettings.From(Of(("Email:Provider", word)));
        settings.Provider.ShouldBe(EmailProvider.Log);
        settings.IsSetUp.ShouldBeTrue();

        var said = Problems(("Email:Provider", word)).Single();
        said.ShouldContain("Email:Provider");
        said.ShouldContain("development");
    }

    [Fact]
    public void SendGrid_needs_a_key()
    {
        Problems(SendGrid(("Email:SendGrid:ApiKey", " "))).Single().ShouldContain("Email:SendGrid:ApiKey");
    }

    [Theory]
    [InlineData("http://api.example.com")]
    [InlineData("nonsense")]
    [InlineData("ftp://api.example.com")]
    public void SendGrid_endpoint_must_be_an_https_address(string endpoint)
    {
        Problems(SendGrid(("Email:SendGrid:Endpoint", endpoint))).Single().ShouldContain("Email:SendGrid:Endpoint");
    }

    [Fact]
    public void Smtp_needs_a_host()
    {
        Problems(Smtp(("Email:Smtp:Host", ""))).Single().ShouldContain("Email:Smtp:Host");
    }

    [Fact]
    public void Smtp_user_name_needs_a_password()
    {
        var said = Problems(Smtp(("Email:Smtp:UserName", "mailer-for-this-test"))).Single();
        said.ShouldContain("Email:Smtp:Password");
        said.ShouldNotContain("mailer-for-this-test");
        Problems(Smtp(("Email:Smtp:UserName", "mailer"), ("Email:Smtp:Password", Password))).ShouldBeEmpty();
    }

    [Fact]
    public void Smtp_port_and_security_must_be_readable()
    {
        Problems(Smtp(("Email:Smtp:Port", "abc"))).Single().ShouldContain("Email:Smtp:Port");
        Problems(Smtp(("Email:Smtp:Port", "0"))).Single().ShouldContain("Email:Smtp:Port");
        Problems(Smtp(("Email:Smtp:Port", "70000"))).Single().ShouldContain("Email:Smtp:Port");
        var said = Problems(Smtp(("Email:Smtp:Security", "tls"))).Single();
        said.ShouldContain("Email:Smtp:Security");
        foreach (var word in new[] { "Auto", "StartTls", "SslOnConnect", "None" })
        {
            said.ShouldContain(word);
        }
    }

    [Fact]
    public void The_other_providers_settings_are_not_asked_for()
    {
        Problems(SendGrid(("Email:Smtp:Port", "abc"), ("Email:Smtp:UserName", "x"))).ShouldBeEmpty();
        Problems(Smtp(("Email:SendGrid:Endpoint", "nonsense"))).ShouldBeEmpty();
    }

    [Fact]
    public void Defaults()
    {
        var settings = EmailSettings.From(Of(("Email:Provider", "Smtp")));
        settings.FromName.ShouldBe("WellStrap");
        settings.SendGrid.Endpoint.ShouldBe("https://api.sendgrid.com");
        settings.Smtp.Port.ShouldBe(587);
        settings.Smtp.Security.ShouldBe(EmailSecurity.Auto);
    }

    [Fact]
    public void Values_are_trimmed_and_read()
    {
        var settings = EmailSettings.From(Of(Smtp(
            ("Email:FromAddress", "  no-reply@example.com "), ("Email:FromName", " Caprock mail "), ("Email:Smtp:Host", " smtp.example.com "),
            ("Email:Smtp:Port", " 465 "), ("Email:Smtp:Security", " sslonconnect "), ("Email:Smtp:UserName", " mailer "), ("Email:Smtp:Password", Password),
            ("Email:SendGrid:ApiKey", $" {Key} "), ("Email:SendGrid:Endpoint", " https://api.eu.example.com/ "))));

        settings.FromAddress.ShouldBe("no-reply@example.com");
        settings.FromName.ShouldBe("Caprock mail");
        settings.Smtp.ShouldBe(new SmtpSettings("smtp.example.com", 465, EmailSecurity.SslOnConnect, "mailer", Password));
        settings.SendGrid.ShouldBe(new SendGridSettings(Key, "https://api.eu.example.com"));
    }

    [Fact]
    public void Unreadable_values_do_not_stop_the_settings_being_read()
    {
        var settings = EmailSettings.From(Of(Smtp(("Email:Smtp:Port", "abc"), ("Email:Smtp:Security", "tls"))));
        settings.Smtp.Port.ShouldBe(587);
        settings.Smtp.Security.ShouldBe(EmailSecurity.Auto);
    }

    [Fact]
    public void Security_none_with_a_user_name_sends_the_password_in_the_clear()
    {
        EmailSettings.From(Of(Smtp(("Email:Smtp:Security", "None"), ("Email:Smtp:UserName", "m"), ("Email:Smtp:Password", Password)))).SendsPasswordInTheClear.ShouldBeTrue();
        EmailSettings.From(Of(Smtp(("Email:Smtp:Security", "None")))).SendsPasswordInTheClear.ShouldBeFalse();
        EmailSettings.From(Of(Smtp(("Email:Smtp:UserName", "m"), ("Email:Smtp:Password", Password)))).SendsPasswordInTheClear.ShouldBeFalse();
        EmailSettings.From(Of(SendGrid(("Email:Smtp:Security", "None"), ("Email:Smtp:UserName", "m")))).SendsPasswordInTheClear.ShouldBeFalse();
    }

    [Fact]
    public void No_problem_sentence_holds_the_key_or_the_password()
    {
        var everythingWrong = Problems(
            ("Email:Provider", "Smtp"), ("Email:FromAddress", "nope"), ("Email:Smtp:Port", "abc"), ("Email:Smtp:Security", "x"),
            ("Email:Smtp:UserName", "u"), ("Email:Smtp:Password", Password), ("Email:SendGrid:ApiKey", Key))
            .Concat(Problems(("Email:Provider", "SendGrid"), ("Email:SendGrid:ApiKey", Key), ("Email:SendGrid:Endpoint", "nonsense"), ("Email:Smtp:Password", Password)))
            .ToList();

        everythingWrong.Count.ShouldBeGreaterThan(4);
        everythingWrong.ShouldAllBe(sentence => !sentence.Contains(Key) && !sentence.Contains(Password));
    }
}
