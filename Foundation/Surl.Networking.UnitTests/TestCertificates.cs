using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// Certificates made at test time with <see cref="CertificateRequest"/> (ADR-0010, section 6):
/// never read from a certificate store or a committed file. Every certificate is valid around
/// <see cref="Now"/>, the instant the tests' <see cref="FixedTimeProvider"/> reports.
/// </summary>
internal static class TestCertificates
{
    // Taken once when the tests start, so the platform's TLS stack, which reads the real clock
    // when it chooses a certificate to present, sees every certificate as valid.
    public static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static readonly Oid ServerAuthentication = new("1.3.6.1.5.5.7.3.1");
    private static readonly Oid ClientAuthentication = new("1.3.6.1.5.5.7.3.2");

    // Each certificate made or imported is keychain work on macOS, which made this project take 12 minutes on an Intel
    // Mac (BL-3015, BL-3021). The tests whose subject is something else share these three, each made once on first use
    // (Lazy is safe for tests running side by side). No test may dispose or change them, so none is declared with
    // using. A test about a certificate's name, dates, key type, chain, trust, import, disposal or a second
    // certificate makes its own with the Create methods below.
    private static readonly Lazy<X509Certificate2> SharedServer = new(CreateEcdsaServerCertificate);

    private static readonly Lazy<X509Certificate2> SharedServable = new(
        () => ServerCertificateImport.ReimportForServing(SharedServer.Value, OperatingSystem.IsLinux()));

    private static readonly Lazy<ServerTlsSettings> SharedSettings = new(
        () => new ServerTlsSettings(SharedServer.Value, [], [], new FixedTimeProvider(Now)));

    /// <summary>The shared ECDSA P-256 server certificate for <c>localhost</c>; never dispose it.</summary>
    public static X509Certificate2 SharedServerCertificate => SharedServer.Value;

    /// <summary>
    /// <see cref="SharedServerCertificate"/> re-imported as Surl serves it, for an <see cref="System.Net.Security.SslStream"/>
    /// a test runs as the server itself; never dispose it.
    /// </summary>
    public static X509Certificate2 SharedServableCertificate => SharedServable.Value;

    /// <summary>
    /// Server settings for <see cref="SharedServerCertificate"/> with no intermediates, no client certificate and the
    /// default TLS versions, at <see cref="Now"/>; never dispose them.
    /// </summary>
    public static ServerTlsSettings SharedServerSettings => SharedSettings.Value;

    /// <summary>A self-signed ECDSA P-256 server certificate for <c>localhost</c>.</summary>
    public static X509Certificate2 CreateEcdsaServerCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([ServerAuthentication], false));

        return request.CreateSelfSigned(Now.AddDays(-1), Now.AddDays(1));
    }

    /// <summary>A self-signed RSA 2048 server certificate for <c>localhost</c>.</summary>
    public static X509Certificate2 CreateRsaServerCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([ServerAuthentication], false));

        return request.CreateSelfSigned(Now.AddDays(-1), Now.AddDays(1));
    }

    /// <summary>A self-signed ECDSA P-256 certificate authority.</summary>
    public static TestCertificateAuthority CreateCertificateAuthority(string subject)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = CreateAuthorityRequest(subject, key);
        var certificate = request.Create(
            request.SubjectName, X509SignatureGenerator.CreateForECDsa(key), Now.AddDays(-10), Now.AddDays(10), RandomNumberGenerator.GetBytes(8));

        return new TestCertificateAuthority(certificate, key);
    }

    /// <summary>
    /// An ECDSA P-256 intermediate certificate authority signed by <paramref name="root"/>. Unlike a self-signed
    /// authority, no platform trims its certificate from a chain as a root.
    /// </summary>
    public static TestCertificateAuthority CreateIntermediateAuthority(TestCertificateAuthority root, string subject)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = CreateAuthorityRequest(subject, key);
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(root.Certificate, true, false));
        var certificate = request.Create(
            root.Certificate.SubjectName, root.SignatureGenerator, Now.AddDays(-5), Now.AddDays(5), RandomNumberGenerator.GetBytes(8));

        return new TestCertificateAuthority(certificate, key);
    }

    private static CertificateRequest CreateAuthorityRequest(string subject, ECDsa key)
    {
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        return request;
    }

    /// <summary>
    /// Removes <paramref name="intermediate"/> from the intermediate certificate authority stores
    /// <see cref="System.Net.Security.SslStreamCertificateContext"/> adds it to on Windows, so a test
    /// run leaves no certificate behind. Elsewhere the context writes no store, and this does nothing.
    /// </summary>
    public static void RemoveFromWindowsIntermediateStores(X509Certificate2 intermediate)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            using var store = new X509Store(StoreName.CertificateAuthority, location);
            try
            {
                store.Open(OpenFlags.ReadWrite);
                store.Remove(intermediate);
            }
            catch (CryptographicException)
            {
                // Without administrator rights LocalMachine cannot be opened for writing, and
                // then the context could not have added the certificate there either.
            }
        }
    }

    /// <summary>
    /// A leaf certificate signed by <paramref name="authority"/>, with its private key, for a test that serves or
    /// presents it; valid from <paramref name="notBefore"/> to <paramref name="notAfter"/>. With
    /// <paramref name="extendedKeyUsage"/> <see langword="null"/> it carries no extended key usage.
    /// </summary>
    public static X509Certificate2 CreateSignedCertificate(
        TestCertificateAuthority authority, Oid? extendedKeyUsage, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var signed = CreatePublicSignedCertificate(key, authority, extendedKeyUsage, notBefore, notAfter);
        var withKey = signed.CopyWithPrivateKey(key);

        if (!OperatingSystem.IsWindows())
        {
            return withKey;
        }

        // Schannel cannot present an ephemeral key, so on Windows the key goes through PKCS#12 as the server's does;
        // it stays exportable, so a leaf can also be handed to ServerTlsSettings. Elsewhere that round trip is only
        // more keychain work on macOS (BL-3039).
        using (withKey)
        {
            return X509CertificateLoader.LoadPkcs12(
                withKey.Export(X509ContentType.Pkcs12),
                password: null,
                X509KeyStorageFlags.DefaultKeySet | X509KeyStorageFlags.Exportable);
        }
    }

    /// <summary>
    /// The certificate <see cref="CreateSignedCertificate"/> makes, without a private key, for a test that only
    /// verifies it: no keychain work on macOS.
    /// </summary>
    public static X509Certificate2 CreatePublicSignedCertificate(
        TestCertificateAuthority authority, Oid? extendedKeyUsage, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        return CreatePublicSignedCertificate(key, authority, extendedKeyUsage, notBefore, notAfter);
    }

    private static X509Certificate2 CreatePublicSignedCertificate(
        ECDsa key, TestCertificateAuthority authority, Oid? extendedKeyUsage, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        var request = new CertificateRequest("CN=surl test leaf", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority.Certificate, true, false));

        if (extendedKeyUsage is not null)
        {
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([extendedKeyUsage], false));
        }

        return request.Create(
            authority.Certificate.SubjectName, authority.SignatureGenerator, notBefore, notAfter, RandomNumberGenerator.GetBytes(8));
    }

    /// <summary>A client certificate for client authentication with its private key, valid around <see cref="Now"/>.</summary>
    public static X509Certificate2 CreateClientCertificate(TestCertificateAuthority authority) =>
        CreateSignedCertificate(authority, ClientAuthentication, Now.AddDays(-1), Now.AddDays(1));

    /// <summary>The certificate <see cref="CreateClientCertificate"/> makes, without a private key.</summary>
    public static X509Certificate2 CreatePublicClientCertificate(TestCertificateAuthority authority) =>
        CreatePublicSignedCertificate(authority, ClientAuthentication, Now.AddDays(-1), Now.AddDays(1));

    /// <summary>The client-authentication extended key usage.</summary>
    public static Oid ClientAuthenticationUsage => ClientAuthentication;

    /// <summary>The server-authentication extended key usage.</summary>
    public static Oid ServerAuthenticationUsage => ServerAuthentication;
}
