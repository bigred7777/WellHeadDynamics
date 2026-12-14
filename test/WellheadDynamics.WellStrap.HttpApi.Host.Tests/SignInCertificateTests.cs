using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Shouldly;
using WellheadDynamics.WellStrap.Security;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>The certificate that signs sign-in tokens outside development: supplied from outside, by thumbprint or by file.</summary>
public class SignInCertificateTests : IDisposable
{
    private const string PassPhrase = "for-this-test-only";
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("signin-cert").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static X509Certificate2 Make(DateTimeOffset from, DateTimeOffset to)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=WellStrap test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(from, to);
    }

    private string File(X509Certificate2 certificate, string name = "signin.pfx")
    {
        var path = Path.Combine(_folder, name);
        System.IO.File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, PassPhrase));
        return path;
    }

    private static IConfiguration Of(params (string Key, string? Value)[] values)
    {
        var all = new Dictionary<string, string?>();
        foreach (var (key, value) in values)
        {
            all[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(all).Build();
    }

    private X509Certificate2 Load(IConfiguration configuration, Func<string, X509Certificate2?>? store = null) =>
        SignInCertificate.Load(configuration, _folder, Now, store ?? (_ => null));

    private string Refused(IConfiguration configuration, Func<string, X509Certificate2?>? store = null)
    {
        var message = Should.Throw<InvalidOperationException>(() => Load(configuration, store)).Message;
        message.ShouldNotContain(PassPhrase);
        return message;
    }

    [Fact]
    public void A_file_is_opened_with_its_passphrase()
    {
        using var made = Make(Now.AddDays(-1), Now.AddYears(1));
        var path = File(made);
        using var loaded = Load(Of(("AuthServer:CertificatePath", path), ("AuthServer:CertificatePassPhrase", PassPhrase)));
        loaded.Thumbprint.ShouldBe(made.Thumbprint);
        loaded.HasPrivateKey.ShouldBeTrue();
    }

    [Fact]
    public void With_no_path_given_the_file_beside_the_site_is_used_as_it_always_was()
    {
        using var made = Make(Now.AddDays(-1), Now.AddYears(1));
        File(made, "openiddict.pfx");
        using var loaded = Load(Of(("AuthServer:CertificatePassPhrase", PassPhrase)));
        loaded.Thumbprint.ShouldBe(made.Thumbprint);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_thumbprint_is_looked_up_in_the_store_however_it_was_pasted(bool lowerCase, bool spaced)
    {
        using var made = Make(Now.AddDays(-1), Now.AddYears(1));
        using var other = Make(Now.AddDays(-1), Now.AddYears(1));
        var pasted = lowerCase ? made.Thumbprint.ToLowerInvariant() : made.Thumbprint;
        pasted = spaced ? " " + string.Join(" ", pasted.Chunk(2).Select(x => new string(x))) + " " : pasted;
        string? asked = null;

        // A file is named as well: the thumbprint wins.
        var loaded = Load(
            Of(("AuthServer:CertificateThumbprint", pasted), ("AuthServer:CertificatePath", File(other)), ("AuthServer:CertificatePassPhrase", PassPhrase)),
            thumbprint =>
            {
                asked = thumbprint;
                return made;
            });

        asked.ShouldBe(made.Thumbprint);
        loaded.Thumbprint.ShouldBe(made.Thumbprint);
    }

    [Fact]
    public void A_thumbprint_that_is_not_in_the_store_says_so_and_how_app_service_puts_it_there()
    {
        var message = Refused(Of(("AuthServer:CertificateThumbprint", "AB12")));
        message.ShouldContain("AuthServer:CertificateThumbprint");
        message.ShouldContain("WEBSITE_LOAD_CERTIFICATES");
    }

    [Fact]
    public void A_file_that_is_not_there_or_will_not_open_says_which()
    {
        Refused(Of(("AuthServer:CertificatePath", Path.Combine(_folder, "nowhere.pfx")), ("AuthServer:CertificatePassPhrase", PassPhrase)))
            .ShouldContain("was not found");

        using var made = Make(Now.AddDays(-1), Now.AddYears(1));
        var path = File(made);
        Refused(Of(("AuthServer:CertificatePath", path), ("AuthServer:CertificatePassPhrase", "wrong")))
            .ShouldContain("could not be opened");
        Refused(Of(("AuthServer:CertificatePath", path))).ShouldContain("could not be opened");
    }

    [Fact]
    public void A_certificate_without_its_private_key_cannot_sign()
    {
        using var made = Make(Now.AddDays(-1), Now.AddYears(1));
        using var publicOnly = X509CertificateLoader.LoadCertificate(made.Export(X509ContentType.Cert));
        Refused(Of(("AuthServer:CertificateThumbprint", made.Thumbprint)), _ => publicOnly).ShouldContain("private key");
    }

    [Fact]
    public void An_expired_certificate_or_one_not_yet_valid_is_refused_with_its_dates()
    {
        using var expired = Make(Now.AddYears(-2), Now.AddDays(-1));
        Refused(Of(("AuthServer:CertificateThumbprint", expired.Thumbprint)), _ => expired).ShouldContain("expired on 2026-12-13");

        using var early = Make(Now.AddDays(2), Now.AddYears(1));
        Refused(Of(("AuthServer:CertificateThumbprint", early.Thumbprint)), _ => early).ShouldContain("not valid until 2026-12-16");
    }
}
