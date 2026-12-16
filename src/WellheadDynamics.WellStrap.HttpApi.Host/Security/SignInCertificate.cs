using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap.Security;

/// <summary>
/// The certificate that signs and encrypts sign-in tokens outside development. It is supplied from
/// outside the deployed files, one of two ways. By thumbprint, it is looked up in the current
/// user's certificate store, which is where Azure App Service on Windows puts a certificate
/// uploaded to it. By path, it is a file opened with a passphrase; with no path given that is
/// openiddict.pfx beside the site, as it has always been. A refusal says what is wrong and never
/// shows the passphrase.
/// </summary>
public static class SignInCertificate
{
    public const string DefaultFile = "openiddict.pfx";

    /// <summary>
    /// Loads the certificate and judges its dates against this moment. This is the one place outside
    /// the tenant clock that reads the machine's clock: a certificate's validity is an instant, the
    /// same everywhere, and it is judged as the site starts, before there is any tenant to ask.
    /// </summary>
    public static X509Certificate2 LoadNow(IConfiguration configuration, string contentRoot) =>
        Load(configuration, contentRoot, DateTimeOffset.UtcNow);

    public static X509Certificate2 Load(
        IConfiguration configuration, string contentRoot, DateTimeOffset now, Func<string, X509Certificate2?>? fromStore = null,
        Func<string, string?, X509KeyStorageFlags, X509Certificate2>? open = null)
    {
        var thumbprint = Clean(configuration[ProductionSettings.CertificateThumbprint]);
        var certificate = thumbprint.Length > 0
            ? (fromStore ?? FromCurrentUserStore)(thumbprint) ?? throw new InvalidOperationException(
                $"No certificate with the thumbprint in {ProductionSettings.CertificateThumbprint} is in the current user's certificate store. "
                + "On Azure App Service, upload the certificate to the app and set the application setting WEBSITE_LOAD_CERTIFICATES to its thumbprint.")
            : FromFile(configuration, contentRoot, open ?? ((file, passPhrase, way) => X509CertificateLoader.LoadPkcs12FromFile(file, passPhrase, way)));

        var from = $"The sign-in certificate ({(thumbprint.Length > 0 ? ProductionSettings.CertificateThumbprint : ProductionSettings.CertificatePath)})";
        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException($"{from} has no private key with it, so it cannot sign anything. Supply it as a .pfx with its key.");
        }

        if (now < certificate.NotBefore.ToUniversalTime())
        {
            throw new InvalidOperationException($"{from} is not valid until {certificate.NotBefore.ToUniversalTime():yyyy-MM-dd}.");
        }

        if (now > certificate.NotAfter.ToUniversalTime())
        {
            throw new InvalidOperationException($"{from} expired on {certificate.NotAfter.ToUniversalTime():yyyy-MM-dd}. Supply a new one.");
        }

        return certificate;
    }

    /// <summary>A thumbprint as the store knows it: no spaces or marks, upper case.</summary>
    private static string Clean(string? thumbprint) =>
        new string((thumbprint ?? "").Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();

    private static X509Certificate2? FromCurrentUserStore(string thumbprint)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false).FirstOrDefault();
    }

    /// <summary>
    /// The ways of opening the file, in the order tried. Windows has to put the private key somewhere
    /// while the certificate is in use. Its usual place is the user's profile, and a site on shared
    /// hosting often has none, which fails with an error that reads like a missing file. So the key
    /// is first kept in memory only, then in the machine's store, and the usual way comes last.
    /// </summary>
    private static readonly X509KeyStorageFlags[] WaysToOpen =
    {
        X509KeyStorageFlags.EphemeralKeySet, X509KeyStorageFlags.MachineKeySet, X509KeyStorageFlags.DefaultKeySet
    };

    private static X509Certificate2 FromFile(
        IConfiguration configuration, string contentRoot, Func<string, string?, X509KeyStorageFlags, X509Certificate2> open)
    {
        var given = configuration[ProductionSettings.CertificatePath];
        var path = Path.GetFullPath(string.IsNullOrWhiteSpace(given) ? DefaultFile : given.Trim(), contentRoot);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"The sign-in certificate file was not found: {path}. Set {ProductionSettings.CertificateThumbprint}, or {ProductionSettings.CertificatePath} to where the file is.");
        }

        var passPhrase = configuration[ProductionSettings.CertificatePassPhrase];
        var reasons = new List<string>();
        foreach (var way in WaysToOpen)
        {
            try
            {
                return open(path, passPhrase, way);
            }
            catch (Exception refused) when (refused is CryptographicException or PlatformNotSupportedException)
            {
                // Not every system offers every way (one has no in-memory keys at all); the next is tried.
                // What the system said, which tells a wrong passphrase from a host that cannot hold
                // the key. It is the system's own sentence and never holds the passphrase; one that
                // somehow did is not repeated.
                var said = refused.Message.Trim();
                if (said.Length > 0 && !reasons.Contains(said) && (string.IsNullOrEmpty(passPhrase) || !said.Contains(passPhrase)))
                {
                    reasons.Add(said);
                }
            }
        }

        throw new InvalidOperationException(
            $"The sign-in certificate file {path} could not be opened. The system said: {string.Join(" / ", reasons)} "
            + $"If that is about a password, check that {ProductionSettings.CertificatePassPhrase} is the passphrase the file was made with "
            + "(in a JSON settings file a backslash or a double quote in it must be written with a backslash before it). "
            + "If it is about a file not found or access denied, the host cannot hold the certificate's private key for this site: "
            + "ask the host to turn on Load User Profile for the site's application pool.");
    }
}
