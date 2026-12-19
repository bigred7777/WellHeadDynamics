using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Settings;

/// <summary>
/// In production the site and the upgrade command must be given their secrets from outside. The
/// ones in the repository are public; a missing one would be filled from them.
/// </summary>
public class ProductionSettingsTests
{
    private const string GoodConnection = "Server=tcp:example.database.test;Database=WellStrap;Authentication=Active Directory Default";
    private const string GoodPassPhrase = "a passphrase chosen for this test only";
    private const string GoodPassword = "Chosen-For-This-Test-1";

    private static Dictionary<string, string?> GoodSite() => new()
    {
        ["ConnectionStrings:Default"] = GoodConnection,
        ["StringEncryption:DefaultPassPhrase"] = GoodPassPhrase,
        ["AuthServer:CertificateThumbprint"] = "AB12CD34EF56AB12CD34EF56AB12CD34EF56AB12",
        ["App:SelfUrl"] = "https://app.example.test",
        ["AuthServer:Authority"] = "https://app.example.test",
    };

    private static Dictionary<string, string?> GoodUpgrade() => new()
    {
        ["ConnectionStrings:Default"] = GoodConnection,
        ["StringEncryption:DefaultPassPhrase"] = GoodPassPhrase,
        ["Seed:AdminPassword"] = GoodPassword,
    };

    private static IConfiguration Of(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static IReadOnlyList<string> Problems(Dictionary<string, string?> values, SettingsFor what, string environment = "Production") =>
        ProductionSettings.Problems(Of(values), environment, what);

    private static Dictionary<string, string?> With(Dictionary<string, string?> values, string key, string? value)
    {
        var copy = new Dictionary<string, string?>(values) { [key] = value };
        if (value == null)
        {
            copy.Remove(key);
        }

        return copy;
    }

    /// <summary>The repository's own settings file for a project, as a developer's machine reads it.</summary>
    private static Dictionary<string, string?> Repository(string project)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "WellheadDynamics.WellStrap.slnx")))
        {
            folder = folder.Parent;
        }

        folder.ShouldNotBeNull();
        var file = Path.Combine(folder!.FullName, "src", project, "appsettings.json");
        return new ConfigurationBuilder().AddJsonFile(file).Build().AsEnumerable().ToDictionary(x => x.Key, x => x.Value);
    }

    [Fact]
    public void Good_settings_have_no_problems()
    {
        Problems(GoodSite(), SettingsFor.Site).ShouldBeEmpty();
        Problems(GoodUpgrade(), SettingsFor.UpgradeCommand).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("development")]
    public void In_development_nothing_is_checked(string environment)
    {
        Problems(new Dictionary<string, string?>(), SettingsFor.Site, environment).ShouldBeEmpty();
        Problems(Repository("WellheadDynamics.WellStrap.HttpApi.Host"), SettingsFor.Site, environment).ShouldBeEmpty();
        Problems(Repository("WellheadDynamics.WellStrap.DbMigrator"), SettingsFor.UpgradeCommand, environment).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("")]
    public void Anything_that_is_not_development_is_checked(string environment)
    {
        Problems(new Dictionary<string, string?>(), SettingsFor.Site, environment).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("ConnectionStrings:Default")]
    [InlineData("StringEncryption:DefaultPassPhrase")]
    [InlineData("App:SelfUrl")]
    [InlineData("AuthServer:Authority")]
    public void The_site_says_which_setting_is_missing_or_blank(string setting)
    {
        foreach (var value in new[] { null, "", "   " })
        {
            var problems = Problems(With(GoodSite(), setting, value), SettingsFor.Site);
            problems.Count.ShouldBe(1);
            problems[0].ShouldStartWith(setting + " ");
            problems[0].ShouldContain("not set");
        }
    }

    [Theory]
    [InlineData("ConnectionStrings:Default")]
    [InlineData("StringEncryption:DefaultPassPhrase")]
    [InlineData("Seed:AdminPassword")]
    public void The_upgrade_command_says_which_setting_is_missing_or_blank(string setting)
    {
        foreach (var value in new[] { null, "", "   " })
        {
            var problems = Problems(With(GoodUpgrade(), setting, value), SettingsFor.UpgradeCommand);
            problems.Count.ShouldBe(1);
            problems[0].ShouldStartWith(setting + " ");
        }
    }

    [Fact]
    public void The_site_needs_a_sign_in_certificate_named_one_way_or_the_other()
    {
        var none = With(GoodSite(), "AuthServer:CertificateThumbprint", null);
        Problems(none, SettingsFor.Site).Single().ShouldContain("AuthServer:CertificateThumbprint");

        var byFile = With(With(none, "AuthServer:CertificatePath", "D:\\certs\\signin.pfx"), "AuthServer:CertificatePassPhrase", GoodPassPhrase);
        Problems(byFile, SettingsFor.Site).ShouldBeEmpty();

        // A file needs its passphrase, and not the one printed in the repository.
        Problems(With(byFile, "AuthServer:CertificatePassPhrase", null), SettingsFor.Site).Single().ShouldStartWith("AuthServer:CertificatePassPhrase ");
        var repository = Repository("WellheadDynamics.WellStrap.HttpApi.Host")["AuthServer:CertificatePassPhrase"];
        Problems(With(byFile, "AuthServer:CertificatePassPhrase", repository), SettingsFor.Site).Single().ShouldContain("public repository");

        // By thumbprint there is no passphrase to judge, so the repository's being there does not matter.
        Problems(With(GoodSite(), "AuthServer:CertificatePassPhrase", repository), SettingsFor.Site).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://localhost:44355")]
    [InlineData("https://LOCALHOST")]
    [InlineData("https://127.0.0.1:5000")]
    [InlineData("not an address")]
    public void The_sites_own_addresses_may_not_be_this_machine_or_nonsense(string address)
    {
        Problems(With(GoodSite(), "App:SelfUrl", address), SettingsFor.Site).Single().ShouldStartWith("App:SelfUrl ");
        Problems(With(GoodSite(), "AuthServer:Authority", address), SettingsFor.Site).Single().ShouldStartWith("AuthServer:Authority ");
    }

    /// <summary>Read from the files themselves, so the check cannot fall out of step with what is committed.</summary>
    [Fact]
    public void Every_secret_in_the_repositorys_own_settings_files_is_refused()
    {
        var site = Problems(Repository("WellheadDynamics.WellStrap.HttpApi.Host"), SettingsFor.Site);
        site.ShouldContain(x => x.StartsWith("ConnectionStrings:Default ") && x.Contains("public repository"));
        site.ShouldContain(x => x.StartsWith("StringEncryption:DefaultPassPhrase ") && x.Contains("public repository"));
        site.ShouldContain(x => x.StartsWith("App:SelfUrl "));
        site.ShouldContain(x => x.StartsWith("AuthServer:Authority "));
        site.ShouldContain(x => x.Contains("AuthServer:CertificateThumbprint"));

        var upgrade = Problems(Repository("WellheadDynamics.WellStrap.DbMigrator"), SettingsFor.UpgradeCommand);
        upgrade.ShouldContain(x => x.StartsWith("ConnectionStrings:Default ") && x.Contains("public repository"));
        upgrade.ShouldContain(x => x.StartsWith("StringEncryption:DefaultPassPhrase ") && x.Contains("public repository"));
        upgrade.ShouldContain(x => x.StartsWith("Seed:AdminPassword "));
    }

    [Fact]
    public void The_repositorys_connection_string_is_known_however_it_is_spaced_or_cased()
    {
        var known = Repository("WellheadDynamics.WellStrap.HttpApi.Host")["ConnectionStrings:Default"]!;
        foreach (var variant in new[] { known.ToUpperInvariant(), known.Replace(";", " ; "), "  " + known + ";" })
        {
            Problems(With(GoodSite(), "ConnectionStrings:Default", variant), SettingsFor.Site).Single().ShouldContain("public repository");
        }
    }

    [Fact]
    public void The_documented_first_password_is_refused_and_a_known_passphrase_with_spaces_round_it_too()
    {
        Problems(With(GoodUpgrade(), "Seed:AdminPassword", WellStrapConsts.AdminPasswordDefaultValue), SettingsFor.UpgradeCommand)
            .Single().ShouldStartWith("Seed:AdminPassword ");
        var known = Repository("WellheadDynamics.WellStrap.DbMigrator")["StringEncryption:DefaultPassPhrase"];
        Problems(With(GoodUpgrade(), "StringEncryption:DefaultPassPhrase", $"  {known} "), SettingsFor.UpgradeCommand)
            .Single().ShouldContain("public repository");
    }

    [Fact]
    public void No_sentence_ever_shows_a_value()
    {
        var site = Repository("WellheadDynamics.WellStrap.HttpApi.Host");
        var upgrade = With(Repository("WellheadDynamics.WellStrap.DbMigrator"), "Seed:AdminPassword", WellStrapConsts.AdminPasswordDefaultValue);
        var said = string.Join("\n", Problems(site, SettingsFor.Site).Concat(Problems(upgrade, SettingsFor.UpgradeCommand)));
        foreach (var secret in new[]
                 {
                     site["StringEncryption:DefaultPassPhrase"], site["AuthServer:CertificatePassPhrase"], site["ConnectionStrings:Default"],
                     WellStrapConsts.AdminPasswordDefaultValue
                 })
        {
            said.ShouldNotContain(secret!);
        }
    }

    [Fact]
    public void Every_problem_is_listed_together_when_starting_is_refused()
    {
        var refused = Should.Throw<InvalidOperationException>(
            () => ProductionSettings.ThrowIfAny(Of(new Dictionary<string, string?>()), "Production", SettingsFor.UpgradeCommand));
        refused.Message.ShouldContain("ConnectionStrings:Default");
        refused.Message.ShouldContain("StringEncryption:DefaultPassPhrase");
        refused.Message.ShouldContain("Seed:AdminPassword");
        refused.Message.ShouldContain("production-settings.md");

        Should.NotThrow(() => ProductionSettings.ThrowIfAny(Of(GoodUpgrade()), "Production", SettingsFor.UpgradeCommand));
        Should.NotThrow(() => ProductionSettings.ThrowIfAny(Of(new Dictionary<string, string?>()), "Development", SettingsFor.Site));
    }

    [Fact]
    public void A_half_set_way_of_sending_mail_stops_the_site_and_not_the_upgrade_command()
    {
        var site = GoodSite();
        site["Email:Provider"] = "SendGrid";
        site["Email:FromAddress"] = "no-reply@example.com";
        Problems(site, SettingsFor.Site).Single().ShouldContain("Email:SendGrid:ApiKey");
        Problems(site, SettingsFor.Site, "Development").ShouldBeEmpty();

        var upgrade = GoodUpgrade();
        upgrade["Email:Provider"] = "SendGrid";
        Problems(upgrade, SettingsFor.UpgradeCommand).ShouldBeEmpty();
    }

    [Fact]
    public void No_way_of_sending_mail_is_not_a_problem()
    {
        Problems(GoodSite(), SettingsFor.Site).ShouldBeEmpty();
    }

    /// <summary>The check seeds nothing, so it needs no administrator password; the rest it needs as the upgrade does.</summary>
    [Fact]
    public void The_check_needs_what_the_upgrade_needs_except_the_administrators_password()
    {
        var withoutPassword = With(GoodUpgrade(), "Seed:AdminPassword", null);
        Problems(withoutPassword, SettingsFor.CheckCommand).ShouldBeEmpty();
        Problems(withoutPassword, SettingsFor.UpgradeCommand).Count.ShouldBe(1);

        var repository = Problems(Repository("WellheadDynamics.WellStrap.DbMigrator"), SettingsFor.CheckCommand);
        repository.Count.ShouldBe(2);
        repository.ShouldContain(x => x.StartsWith("ConnectionStrings:Default "));
        repository.ShouldContain(x => x.StartsWith("StringEncryption:DefaultPassPhrase "));

        Should.Throw<System.InvalidOperationException>(() =>
                ProductionSettings.ThrowIfAny(Of(Repository("WellheadDynamics.WellStrap.DbMigrator")), "Production", SettingsFor.CheckCommand))
            .Message.ShouldStartWith("The check will not start outside development");
    }
}
