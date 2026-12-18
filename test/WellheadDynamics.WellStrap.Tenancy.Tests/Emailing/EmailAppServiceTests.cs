using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Settings;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Emailing;

/// <summary>
/// The host side's look at how the site sends mail. It shows that a key or password is there and
/// never what it is, and its test message can go only to the caller's own address.
/// </summary>
public class EmailAppServiceTests : WellStrapTenancyTestBase
{
    private const string Key = "SG.a-key-made-up-for-this-test";
    private const string Password = "a-password-made-up-for-this-test";

    private sealed class Stage : MailProviders
    {
        public Stage() : base(new ConfigurationBuilder().Build(), Microsoft.Extensions.Logging.Abstractions.NullLogger<MailProviders>.Instance)
        {
        }

        public EmailSettings Given { get; set; } = SendGrid;
        public Recording Provider { get; } = new();
        public override EmailSettings Settings => Given;
        public override IMailProvider? Current => Given.IsSetUp ? Provider : null;
    }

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

    private static readonly EmailSettings SendGrid = new(
        EmailProvider.SendGrid, "no-reply@example.com", "WellStrap",
        new SendGridSettings(Key, SendGridSettings.DefaultEndpoint), new SmtpSettings(null, 587, EmailSecurity.Auto, null, null));

    private static readonly EmailSettings Smtp = new(
        EmailProvider.Smtp, "no-reply@example.com", "Caprock mail",
        new SendGridSettings(null, SendGridSettings.DefaultEndpoint), new SmtpSettings("smtp.example.com", 587, EmailSecurity.Auto, "mailer", Password));

    private static readonly EmailSettings Nothing = new(
        EmailProvider.None, null, "WellStrap", new SendGridSettings(null, SendGridSettings.DefaultEndpoint), new SmtpSettings(null, 587, EmailSecurity.Auto, null, null));

    protected override void AfterAddApplication(IServiceCollection services)
    {
        base.AfterAddApplication(services);
        services.Replace(ServiceDescriptor.Singleton<MailProviders, Stage>());
    }

    private Stage Mail => (Stage)GetRequiredService<MailProviders>();
    private IEmailAppService Service => GetRequiredService<IEmailAppService>();

    [Fact]
    public async Task Shows_the_mail_service_and_never_the_key()
    {
        var status = await Service.GetAsync();

        status.IsSetUp.ShouldBeTrue();
        status.Provider.ShouldBe("SendGrid");
        status.HasKey.ShouldBeTrue();
        status.From.ShouldBe("WellStrap <no-reply@example.com>");
        status.Server.ShouldBeNull();
        status.YourAddress.ShouldBe("admin@abp.io");
        JsonSerializer.Serialize(status).ShouldNotContain(Key);
    }

    [Fact]
    public async Task Shows_the_mail_server_and_never_the_password()
    {
        Mail.Given = Smtp;

        var status = await Service.GetAsync();

        status.Provider.ShouldBe("Smtp");
        status.Server.ShouldBe("smtp.example.com");
        status.Port.ShouldBe(587);
        status.Security.ShouldBe("StartTls");
        status.UserName.ShouldBe("mailer");
        status.HasPassword.ShouldBeTrue();
        status.HasKey.ShouldBeFalse();
        status.From.ShouldBe("Caprock mail <no-reply@example.com>");
        status.SendsPasswordInTheClear.ShouldBeFalse();
        JsonSerializer.Serialize(status).ShouldNotContain(Password);
    }

    [Fact]
    public async Task Shows_when_mail_only_goes_to_the_log()
    {
        Mail.Given = Nothing with { Provider = EmailProvider.Log };

        var status = await Service.GetAsync();

        status.IsSetUp.ShouldBeTrue();
        status.Provider.ShouldBe("Log");
        status.From.ShouldBeNull();
        status.Server.ShouldBeNull();
    }

    [Fact]
    public async Task Says_when_the_password_would_travel_unprotected()
    {
        Mail.Given = Smtp with { Smtp = Smtp.Smtp with { Security = EmailSecurity.None } };
        var status = await Service.GetAsync();
        status.SendsPasswordInTheClear.ShouldBeTrue();
        status.Security.ShouldBe("None");
    }

    [Fact]
    public async Task Not_set_up_says_so_and_has_nothing_to_test()
    {
        Mail.Given = Nothing;

        var status = await Service.GetAsync();
        status.IsSetUp.ShouldBeFalse();
        status.Provider.ShouldBeNull();
        status.From.ShouldBeNull();

        (await Should.ThrowAsync<BusinessException>(() => Service.SendTestAsync())).Code.ShouldBe("WellStrap:Email:NotSetUp");
    }

    [Fact]
    public async Task A_test_goes_to_the_callers_own_address_and_nowhere_else()
    {
        var result = await Service.SendTestAsync();

        result.Sent.ShouldBeTrue();
        result.To.ShouldBe("admin@abp.io");
        result.Kind.ShouldBeNull();
        var sent = Mail.Provider.Sent.ShouldHaveSingleItem();
        sent.To.ShouldBe("admin@abp.io");
        sent.Subject.ShouldBe(PasswordMessage.TestSubject);
        sent.Text.ShouldContain("Mail from this site is working");
        typeof(IEmailAppService).GetMethod(nameof(IEmailAppService.SendTestAsync))!.GetParameters().ShouldBeEmpty("there is no way to name another address");
    }

    [Fact]
    public async Task A_test_that_fails_says_what_was_answered_and_which_kind()
    {
        Mail.Provider.Throws = new MailNotSentException(MailFaultKind.KeyOrSignInRefused, "401 The provided authorization grant is invalid, expired, or revoked");

        var result = await Service.SendTestAsync();

        result.Sent.ShouldBeFalse();
        result.To.ShouldBe("admin@abp.io");
        result.Kind.ShouldBe("KeyOrSignInRefused");
        result.Said.ShouldBe("401 The provided authorization grant is invalid, expired, or revoked");
    }

    [Fact]
    public async Task No_address_of_your_own_is_refused_and_said()
    {
        var noAddress = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString()), new Claim(AbpClaimTypes.UserName, "nomail")
        }, "test"));

        using (GetRequiredService<ICurrentPrincipalAccessor>().Change(noAddress))
        {
            (await Service.GetAsync()).YourAddress.ShouldBeNull();
            (await Should.ThrowAsync<BusinessException>(() => Service.SendTestAsync())).Code.ShouldBe("WellStrap:Email:NoAddressOfYourOwn");
        }

        Mail.Provider.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_the_host_side_may_look_or_send()
    {
        var tenant = await GetRequiredService<ITenantAdminAppService>().CreateAsync(new CreateTenantDto
        {
            Name = "mailtenant", Tier = TenantTier.Shared, AdminEmailAddress = "admin@mailtenant.test", AdminPassword = "1q2w3E*"
        });

        using (CurrentTenant.Change(tenant.Id))
        {
            (await Should.ThrowAsync<BusinessException>(() => Service.GetAsync())).Code.ShouldBe("WellStrap:Email:HostSideOnly");
            (await Should.ThrowAsync<BusinessException>(() => Service.SendTestAsync())).Code.ShouldBe("WellStrap:Email:HostSideOnly");
        }

        Mail.Provider.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Needs_the_permission_to_manage_tenants()
    {
        using (GetRequiredService<TestPermissions>().Deny(WellStrapPermissions.Tenants.Default))
        {
            await Should.ThrowAsync<AbpAuthorizationException>(() => Service.GetAsync());
            await Should.ThrowAsync<AbpAuthorizationException>(() => Service.SendTestAsync());
        }
    }
}
