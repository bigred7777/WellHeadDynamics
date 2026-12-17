using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using WellheadDynamics.WellStrap.Security;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>
/// The keys that seal sign-in cookies and form tokens. Kept only in memory, every restart of the
/// site signs everyone out and refuses any form already on someone's screen. On shared hosting the
/// site restarts whenever it has been idle.
/// </summary>
public class CookieKeysTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ws-keys-" + Guid.NewGuid().ToString("N"));

    public CookieKeysTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static IConfiguration Of(string? folder) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:KeysFolder"] = folder }).Build();

    private IDataProtector SiteStartedWith(string folder)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        CookieKeys.Keep(services, folder, NullLogger.Instance).ShouldBeTrue();
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>().CreateProtector("a form token");
    }

    [Theory]
    [InlineData("Production", null, "keys")]
    [InlineData("Production", "", "keys")]
    [InlineData("Staging", null, "keys")]
    [InlineData("Production", "kept/elsewhere", "kept/elsewhere")]
    [InlineData("Development", "kept/elsewhere", "kept/elsewhere")]
    public void Outside_development_the_keys_are_kept_in_a_folder_beside_the_site_or_where_the_setting_says(
        string environment, string? setting, string expected)
    {
        CookieKeys.FolderFor(Of(setting), environment, _root).ShouldBe(Path.GetFullPath(expected, _root));
    }

    [Fact]
    public void A_folder_given_in_full_is_used_as_given()
    {
        var elsewhere = Path.Combine(_root, "somewhere", "else");
        CookieKeys.FolderFor(Of(elsewhere), "Production", "/the/site").ShouldBe(elsewhere);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void In_development_they_stay_where_the_machine_keeps_them_unless_a_folder_is_asked_for(string? setting)
    {
        CookieKeys.FolderFor(Of(setting), "Development", _root).ShouldBeNull();
    }

    [Fact]
    public void What_the_site_sealed_before_a_restart_it_can_open_after()
    {
        var folder = Path.Combine(_root, "keys");
        var sealedBefore = SiteStartedWith(folder).Protect("the form on someone's screen");

        SiteStartedWith(folder).Unprotect(sealedBefore).ShouldBe("the form on someone's screen");
        Directory.GetFiles(folder, "*.xml").ShouldNotBeEmpty();
    }

    [Fact]
    public void Moving_the_sites_own_files_does_not_change_which_keys_are_its_own()
    {
        // The name the keys are kept under is fixed, where the default is the folder the site runs from.
        var services = new ServiceCollection();
        services.AddLogging();
        CookieKeys.Keep(services, Path.Combine(_root, "keys"), NullLogger.Instance);
        services.BuildServiceProvider().GetRequiredService<Microsoft.Extensions.Options.IOptions<DataProtectionOptions>>()
            .Value.ApplicationDiscriminator.ShouldBe(CookieKeys.Name);
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_said_and_the_site_carries_on_as_before()
    {
        var aFile = Path.Combine(_root, "not-a-folder");
        File.WriteAllText(aFile, "");
        var said = new List<string>();
        var services = new ServiceCollection();

        CookieKeys.Keep(services, aFile, new Said(said)).ShouldBeFalse();

        services.ShouldBeEmpty();
        said.Single().ShouldContain(aFile);
        said.Single().ShouldContain("App:KeysFolder");
    }

    private sealed class Said(List<string> lines) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Add(formatter(state, exception));
    }
}
