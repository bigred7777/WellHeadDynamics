using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.Settings;

/// <summary>Which program is asking: each needs its own set of secrets.</summary>
public enum SettingsFor
{
    Site,
    UpgradeCommand,

    /// <summary>The upgrade command asked only to check. It seeds nothing, so it needs no administrator password.</summary>
    CheckCommand
}

/// <summary>
/// What must be supplied from outside before WellStrap runs anywhere but a developer's machine.
/// The settings files in the repository hold values so that development works with no setup. The
/// repository is public, so those values are known to everyone. Outside development the site and
/// the upgrade command refuse to start on one of them, or with one missing, and say which.
/// A problem names the setting and never shows its value. The repository's values are held here
/// only as fingerprints, so that this file does not repeat them.
/// </summary>
public static class ProductionSettings
{
    public const string ConnectionString = "ConnectionStrings:Default";
    public const string EncryptionPassPhrase = "StringEncryption:DefaultPassPhrase";
    public const string CertificateThumbprint = "AuthServer:CertificateThumbprint";
    public const string CertificatePath = "AuthServer:CertificatePath";
    public const string CertificatePassPhrase = "AuthServer:CertificatePassPhrase";
    public const string SelfUrl = "App:SelfUrl";
    public const string Authority = "AuthServer:Authority";
    public const string AdminPassword = "Seed:AdminPassword";

    /// <summary>Where the settings are explained.</summary>
    public const string Guide = "docs/operations/production-settings.md";

    // SHA-256 of the values in the repository's settings files. A test reads those files and
    // requires each to be caught, so a change to a file without a change here fails the build's tests.
    private static readonly Dictionary<string, string> Known = new()
    {
        [ConnectionString] = "309c0e1b81d5bfe9e4e9224fe07b4c043612eae71591f790d10d8e2adb9658a7",
        [EncryptionPassPhrase] = "670f5239572c1bec59790d6088c18ef642ff4e731040a25105d786e3d5913a3a",
        [CertificatePassPhrase] = "0ccd87899ffac754d2b49b614de9961fd7e0eeb5dd60770c26036981c78c87f8",
    };

    /// <summary>True for every environment but Development, so a server with no environment named is checked.</summary>
    public static bool Applies(string? environmentName) => !string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the value is the one in the public repository for that setting.</summary>
    public static bool IsKnown(string setting, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (setting == AdminPassword)
        {
            return value.Trim() == WellStrapConsts.AdminPasswordDefaultValue;
        }

        // A connection string means the same however it is spaced or cased, so it is judged without either.
        var text = setting == ConnectionString
            ? string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant().TrimEnd(';')
            : value.Trim();
        return Known.TryGetValue(setting, out var fingerprint)
            && Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Equals(fingerprint, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What stops this program from running here, one plain sentence each. Empty when nothing does.</summary>
    public static IReadOnlyList<string> Problems(IConfiguration configuration, string? environmentName, SettingsFor what)
    {
        var problems = new List<string>();
        if (!Applies(environmentName))
        {
            return problems;
        }

        void Secret(string setting, string whatItIs)
        {
            var value = configuration[setting];
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"{setting} is not set. It is {whatItIs}.");
            }
            else if (IsKnown(setting, value))
            {
                problems.Add($"{setting} still has the value from the public repository, which everyone knows. Choose another: it is {whatItIs}.");
            }
        }

        void Address(string setting, string whatItIs)
        {
            var value = configuration[setting];
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"{setting} is not set. It is {whatItIs}.");
            }
            else if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http"))
            {
                problems.Add($"{setting} is not a web address. It is {whatItIs}.");
            }
            else if (address.IsLoopback)
            {
                problems.Add($"{setting} is still an address on this machine. It is {whatItIs}.");
            }
        }

        Secret(ConnectionString, "the central database's connection string");
        Secret(EncryptionPassPhrase, "what encrypts each dedicated tenant's connection string, and must be the same for the site and the upgrade command");

        if (what == SettingsFor.Site)
        {
            if (string.IsNullOrWhiteSpace(configuration[CertificateThumbprint]))
            {
                if (string.IsNullOrWhiteSpace(configuration[CertificatePath]))
                {
                    problems.Add(
                        $"Neither {CertificateThumbprint} nor {CertificatePath} is set. One of them must say where the certificate that signs sign-in tokens is.");
                }
                else
                {
                    Secret(CertificatePassPhrase, "the passphrase of the certificate file that signs sign-in tokens");
                }
            }

            Address(SelfUrl, "the address people reach the site on");
            Address(Authority, "the address sign-in tokens are issued from");

            // Mail is not needed to run, so none given is no problem. A way half given is a mistake.
            problems.AddRange(EmailSettings.Problems(configuration));
        }
        else if (what == SettingsFor.UpgradeCommand)
        {
            var password = configuration[AdminPassword];
            if (string.IsNullOrWhiteSpace(password))
            {
                problems.Add($"{AdminPassword} is not set. It is the password the host administrator is created with.");
            }
            else if (IsKnown(AdminPassword, password))
            {
                problems.Add($"{AdminPassword} is the password printed in the guide, which everyone knows. Choose another.");
            }
        }

        return problems;
    }

    public static string ProgramName(SettingsFor what) => what switch
    {
        SettingsFor.Site => "The site",
        SettingsFor.CheckCommand => "The check",
        _ => "The upgrade command"
    };

    /// <summary>Refuses to go on when there is any problem, listing them all.</summary>
    public static void ThrowIfAny(IConfiguration configuration, string? environmentName, SettingsFor what)
    {
        var problems = Problems(configuration, environmentName, what);
        if (problems.Count == 0)
        {
            return;
        }

        var program = ProgramName(what);
        throw new InvalidOperationException(
            $"{program} will not start outside development with these settings:{Environment.NewLine}"
            + string.Join(Environment.NewLine, problems.Select(x => " - " + x))
            + $"{Environment.NewLine}Each setting and how to supply it is in {Guide}.");
    }
}
