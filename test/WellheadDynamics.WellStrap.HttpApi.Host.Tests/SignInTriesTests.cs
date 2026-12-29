using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using WellheadDynamics.WellStrap.SignIn;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>The setting, what counts as a try, and the counting itself, each on its own.</summary>
public class SignInTriesRulesTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static IConfiguration With(string? value) =>
        new ConfigurationBuilder().AddInMemoryCollection(value == null ? new Dictionary<string, string?>() : new() { [SignInTries.SettingName] = value }).Build();

    [Theory]
    [InlineData(null, 20, false)]
    [InlineData("20", 20, false)]
    [InlineData("0", 0, false)]
    [InlineData("5", 5, false)]
    [InlineData(" 7 ", 7, false)]
    [InlineData("", 20, false)]
    [InlineData("abc", 20, true)]
    [InlineData("-1", 20, true)]
    [InlineData("2.5", 20, true)]
    [InlineData("99999999999999999999", 20, true)]
    public void The_setting_is_twenty_unless_it_is_a_whole_number_of_nothing_or_more(string? value, int limit, bool problem)
    {
        var (read, said) = SignInTries.PerMinute(With(value));

        read.ShouldBe(limit);
        (said != null).ShouldBe(problem);
        if (problem)
        {
            said.ShouldContain(SignInTries.SettingName);
            said.ShouldContain("20");
        }
    }

    [Theory]
    [InlineData("POST", "/Account/Login", true)]
    [InlineData("POST", "/account/login/", true)]
    [InlineData("POST", "/Account/ForgotPassword", true)]
    [InlineData("POST", "/ACCOUNT/FORGOTPASSWORD", true)]
    [InlineData("GET", "/Account/Login", false)]
    [InlineData("GET", "/Account/ForgotPassword", false)]
    [InlineData("POST", "/Account/ResetPassword", false)]
    [InlineData("POST", "/Account/LoginSomething", false)]
    [InlineData("POST", "/api/app/wells", false)]
    [InlineData("POST", "/connect/token", false)]
    public void Sending_either_form_is_a_try_and_nothing_else_is(string method, string path, bool counted)
    {
        SignInTries.Counted(method, path).ShouldBe(counted);
    }

    [Fact]
    public void An_address_has_so_many_tries_a_minute_and_each_address_its_own()
    {
        var clock = new Clock();
        var limiter = new SignInTriesLimiter(3, clock);

        new[] { 1, 2, 3, 4, 5 }.Select(_ => limiter.Allow("10.0.0.1")).ShouldBe(new[] { true, true, true, false, false });
        limiter.Allow("10.0.0.2").ShouldBeTrue();

        clock.Now = clock.Now.AddSeconds(59);
        limiter.Allow("10.0.0.1").ShouldBeFalse();
        clock.Now = clock.Now.AddSeconds(1);
        limiter.Allow("10.0.0.1").ShouldBeTrue();
        // A refused try did not start the minute again: the three of the new minute are whole.
        limiter.Allow("10.0.0.1").ShouldBeTrue();
        limiter.Allow("10.0.0.1").ShouldBeTrue();
        limiter.Allow("10.0.0.1").ShouldBeFalse();
    }

    [Fact]
    public void Addresses_not_heard_from_for_a_minute_are_forgotten()
    {
        var clock = new Clock();
        var limiter = new SignInTriesLimiter(3, clock);
        for (var i = 0; i < 5000; i++)
        {
            limiter.Allow("10.1." + (i / 250) + "." + (i % 250));
        }

        limiter.Remembered.ShouldBe(5000);
        clock.Now = clock.Now.AddMinutes(2);
        limiter.Allow("10.9.9.9");

        limiter.Remembered.ShouldBe(1);
    }
}

/// <summary>The limit as a person meets it at the sign-in page.</summary>
public class SignInTriesTests : SignInTestBase
{
    private const string AddressHeader = "X-Test-Address";
    private const string Wait = "Too many sign-in tries from here. Wait a minute and try again.";

    /// <summary>Gives a request the network address its header names, as a connection would have.</summary>
    private sealed class FromAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[AddressHeader].ToString(), out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                await following();
            });
            next(app);
        };
    }

    private sealed class Lines : ILoggerProvider, ILogger
    {
        public readonly List<string> Written = new();
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Written)
            {
                Written.Add(formatter(state, exception));
            }
        }
    }

    private readonly Lines _log = new();
    private WebApplicationFactory<global::Program>? _host;

    protected override IServiceProvider Services => _host!.Services;

    private WebApplicationFactory<global::Program> HostWith(string limit)
    {
        TestSettings.Override.Value = new Dictionary<string, string?> { [SignInTries.SettingName] = limit };
        return _host ??= Factory.WithWebHostBuilder(builder => builder
            .ConfigureLogging(logging => logging.AddProvider(_log))
            .ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new FromAddress())));
    }

    private HttpClient From(string address, string host)
    {
        var client = _host!.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"https://{host}") });
        client.DefaultRequestHeaders.Add(AddressHeader, address);
        return client;
    }

    /// <summary>Opens the sign-in page and sends the form. Returns the page that comes back.</summary>
    private static async Task<string> SignInAsync(HttpClient client, string userName, string password)
    {
        var page = await client.GetStringAsync("/Account/Login");
        var answer = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LoginInput.UserNameOrEmailAddress"] = userName, ["LoginInput.Password"] = password,
            ["Action"] = "Login", ["__RequestVerificationToken"] = Token(page)
        }));
        return await answer.Content.ReadAsStringAsync();
    }

    private static async Task<string> AskForLinkAsync(HttpClient client, string email)
    {
        var page = await client.GetStringAsync("/Account/ForgotPassword");
        var answer = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email, ["__RequestVerificationToken"] = Token(page)
        }));
        return await answer.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task The_fourth_try_in_a_minute_from_one_address_is_told_to_wait_and_is_not_looked_at()
    {
        HostWith("3");
        var tenant = (await _host!.Services.GetRequiredService<ITenantAdminAppService>().CreateAsync(new CreateTenantDto
        {
            Name = "tries", Tier = TenantTier.Shared, AdminEmailAddress = "admin@tries.test", AdminPassword = OldPassword
        })).Id;
        var host = $"tries.{Domain}";
        var here = From("203.0.113.7", host);

        // Looking at the page is not a try, however often.
        for (var i = 0; i < 10; i++)
        {
            (await here.GetStringAsync("/Account/Login")).ShouldNotContain(Wait);
        }

        (await SignInAsync(here, "admin", Wrong)).ShouldContain("did not sign you in");
        (await SignInAsync(here, "nobody", Wrong)).ShouldContain("did not sign you in");
        // Asking for a link is counted with them.
        (await AskForLinkAsync(here, "nobody@tries.test")).ShouldNotContain(Wait);

        var refused = await SignInAsync(here, "admin", Wrong);
        refused.ShouldContain(Wait);
        refused.ShouldContain("data-ws-page=\"login\"");
        refused.ShouldNotContain("did not sign you in");
        // The account has one wrong try against it, the one that was looked at; not two.
        (await AccountAsync(tenant, "admin")).WrongTries.ShouldBe(1);

        // Not even the right password gets through while the address waits,
        (await SignInAsync(here, "admin", OldPassword)).ShouldContain(Wait);
        // nor a request for a link, which is told the same on its own page.
        var link = await AskForLinkAsync(here, "admin@tries.test");
        link.ShouldContain(Wait);
        link.ShouldContain("data-ws-page=\"forgot-password\"");
        _host!.Services.GetRequiredService<RecordingEmailSender>().Sent.ShouldBeEmpty();

        // Someone at another address is not affected, on this tenant or another site address.
        (await SignInAsync(From("203.0.113.8", host), "admin", OldPassword)).ShouldNotContain("data-ws-page=\"login\"");

        lock (_log.Written)
        {
            _log.Written.Count(x => x.Contains("sign-in tries") && x.Contains("3 a minute")).ShouldBe(1);
            _log.Written.Where(x => x.Contains("203.0.113.7") && x.Contains("refused")).ShouldNotBeEmpty();
            _log.Written.ShouldNotContain(x => x.Contains("203.0.113.8") && x.Contains("refused"));
        }
    }

    [Fact]
    public async Task At_nothing_the_limit_is_off()
    {
        HostWith("0");
        await _host!.Services.GetRequiredService<ITenantAdminAppService>().CreateAsync(new CreateTenantDto
        {
            Name = "off", Tier = TenantTier.Shared, AdminEmailAddress = "admin@off.test", AdminPassword = OldPassword
        });
        var here = From("203.0.113.9", $"off.{Domain}");

        for (var i = 0; i < 30; i++)
        {
            (await SignInAsync(here, "nobody" + i, Wrong)).ShouldContain("did not sign you in");
        }

        lock (_log.Written)
        {
            _log.Written.Count(x => x.Contains("sign-in tries") && x.Contains("off")).ShouldBe(1);
        }
    }

    [Fact]
    public async Task A_setting_that_makes_no_sense_leaves_the_site_running_at_twenty()
    {
        HostWith("plenty");
        var here = From("203.0.113.10", Domain);

        for (var i = 0; i < 20; i++)
        {
            (await SignInAsync(here, "nobody" + i, Wrong)).ShouldContain("did not sign you in");
        }

        (await SignInAsync(here, "nobody", Wrong)).ShouldContain(Wait);
        lock (_log.Written)
        {
            _log.Written.ShouldContain(x => x.Contains(SignInTries.SettingName) && x.Contains("plenty"));
        }
    }
}
