using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Surl.TlsSrp;

namespace Surl.Networking;

/// <summary>
/// Server-side TLS settings (ADR-0010, sections 3 and 5; ADR-0122 decision 5; ADR-0157):
/// either the certificate every listener given them serves, its intermediates, and the trust anchors that verify
/// a client certificate, served through <see cref="System.Net.Security.SslStream"/> or, for the
/// TLS 1.3 handshakes <see cref="ServerTlsHandshake"/> gives it where <c>SslStream</c> has no TLS 1.3
/// server, through <see cref="Surl.Tls13Stream.Tls13ServerStream"/>; or, made by
/// <see cref="ForTlsSrp"/>, the SRP accounts every such listener serves TLS-SRP with instead, through
/// <see cref="TlsSrpServer"/> and its <see cref="TlsSrpStream"/>. Every server handshake over a
/// stream connection (TCP, Unix domain socket or FTP data) from a listener or data-connection opener
/// given these settings runs under them. <c>Surl.Composition</c> makes at most one for each server
/// start, so a process running several servers can hold several.
/// </summary>
/// <remarks>
/// The certificate is exported to PKCS#12 in memory and re-imported for serving (ADR-0010,
/// section 6), because Schannel cannot serve an ephemeral key. Disposing the settings disposes
/// that re-imported copy, which on Windows deletes its temporary key container.
/// </remarks>
public sealed class ServerTlsSettings : IDisposable
{
    private readonly X509Certificate2? servingCertificate;
    private readonly SslStreamCertificateContext? certificateContext;
    private readonly ClientCertificateVerifier? clientCertificateVerifier;
    private readonly byte[][] intermediateCertificateChain = [];
    private readonly IntermediateStoreLeases? intermediateStoreLeases;
    private readonly IReadOnlyList<X509Certificate2> leasedIntermediates = [];
    private bool released;

    private static SslStreamCertificateContext CreateOfflineCertificateContext(
        X509Certificate2 certificate, X509Certificate2Collection intermediates) =>
        SslStreamCertificateContext.Create(certificate, intermediates, offline: true);

    /// <summary>
    /// Creates the settings for serving <paramref name="certificate"/>.
    /// </summary>
    /// <param name="certificate">
    /// The server certificate, with an exportable private key (as <see cref="System.Security.Cryptography.X509Certificates.CertificateRequest"/>,
    /// a PEM import, or a PKCS#12 import with <see cref="X509KeyStorageFlags.Exportable"/> give). The caller keeps ownership of it.
    /// </param>
    /// <param name="intermediateCertificates">The intermediates sent after it in the handshake, in order; empty for none.</param>
    /// <param name="clientTrustAnchors">
    /// The certificates <c>--cacert</c> names. Empty: no client certificate is requested. Not
    /// empty: every handshake requires a client certificate that chains to one of them.
    /// </param>
    /// <param name="timeProvider">Supplies the time a client certificate chain is verified at.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="certificate"/> has no private key.</exception>
    /// <param name="createCertificateContext">
    /// Makes the certificate context from the serving certificate and the intermediates;
    /// <see langword="null"/> makes it with <see cref="SslStreamCertificateContext.Create(X509Certificate2, X509Certificate2Collection?, bool, SslCertificateTrust?)"/>, offline.
    /// </param>
    /// <param name="intermediateStoreLeases">
    /// Puts the intermediates into the user's intermediate store and counts the settings sharing it that serve them, so the
    /// last one disposed removes them (ADR-0208, ADR-0238); <see langword="null"/> counts for these settings alone.
    /// </param>
    /// <exception cref="CryptographicException">The certificate context cannot be built, as when Windows' chain engine fails on a crowded certificate store (ADR-0208).</exception>
    public ServerTlsSettings(
        X509Certificate2 certificate,
        IReadOnlyList<X509Certificate2> intermediateCertificates,
        IReadOnlyList<X509Certificate2> clientTrustAnchors,
        TimeProvider timeProvider,
        Func<X509Certificate2, X509Certificate2Collection, SslStreamCertificateContext>? createCertificateContext = null,
        IntermediateStoreLeases? intermediateStoreLeases = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(intermediateCertificates);
        ArgumentNullException.ThrowIfNull(clientTrustAnchors);
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (!certificate.HasPrivateKey)
        {
            throw new ArgumentException("A server certificate needs its private key.", nameof(certificate));
        }

        intermediateCertificateChain = [.. intermediateCertificates.Select(intermediate => intermediate.RawData)];
        servingCertificate = ServerCertificateImport.ReimportForServing(certificate, OperatingSystem.IsLinux());
        this.intermediateStoreLeases = intermediateStoreLeases ?? new IntermediateStoreLeases();
        leasedIntermediates = this.intermediateStoreLeases.Acquire(intermediateCertificates);
        try
        {
            certificateContext = (createCertificateContext ?? CreateOfflineCertificateContext)(
                servingCertificate, [.. intermediateCertificates]);
        }
        catch
        {
            servingCertificate.Dispose();
            this.intermediateStoreLeases.Release(leasedIntermediates);
            throw;
        }

        clientCertificateVerifier = clientTrustAnchors.Count == 0
            ? null
            : new ClientCertificateVerifier(clientTrustAnchors, timeProvider);
    }

    private ServerTlsSettings(TlsSrpAccounts accounts, RandomNumberGenerator random, TlsSrpServerCertificate? certificate)
    {
        TlsSrpAccounts = accounts;
        TlsSrpRandom = random;
        TlsSrpCertificate = certificate;
    }

    /// <summary>
    /// Creates the settings for serving TLS-SRP on every listener (ADR-0122 decisions 2 and 5): no
    /// certificate unless one is given, the three unsigned SRP suites, TLS 1.2 only, no client
    /// certificate. A certificate adds the three suites its key signs - the RSA-signed
    /// <c>TLS_SRP_SHA_RSA_*</c> suites for an RSA key, the DSS-signed <c>TLS_SRP_SHA_DSS_*</c> suites
    /// for a DSA key - served only when the key can make a signature scheme the ClientHello's
    /// <c>signature_algorithms</c> names, or the ClientHello sends no such extension.
    /// </summary>
    /// <param name="accounts">The SRP accounts a client may log in as.</param>
    /// <param name="random">
    /// The source of each handshake's server random, <c>b</c> and explicit IVs, shared by every
    /// handshake: <see cref="RandomNumberGenerator.Create()"/> in production.
    /// </param>
    /// <param name="certificate">
    /// The certificate chain and key that sign the SRP key exchange, or <see langword="null"/> to
    /// offer only the unsigned suites.
    /// </param>
    /// <returns>The settings, which own nothing to dispose.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="accounts"/> or <paramref name="random"/> is <see langword="null"/>.</exception>
    public static ServerTlsSettings ForTlsSrp(
        TlsSrpAccounts accounts, RandomNumberGenerator random, TlsSrpServerCertificate? certificate = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(random);

        return new ServerTlsSettings(accounts, random, certificate);
    }

    /// <summary>
    /// The SRP accounts every handshake serves TLS-SRP with, through <see cref="TlsSrpServer"/> and
    /// its <see cref="TlsSrpStream"/>, or <see langword="null"/> when the settings serve a certificate,
    /// through <see cref="System.Net.Security.SslStream"/> or, where
    /// <see cref="ServerTlsHandshake"/> chooses it, <see cref="Surl.Tls13Stream.Tls13ServerStream"/>.
    /// </summary>
    public TlsSrpAccounts? TlsSrpAccounts { get; }

    /// <summary>The random source <see cref="ForTlsSrp"/> was given; <see langword="null"/> otherwise.</summary>
    internal RandomNumberGenerator? TlsSrpRandom { get; }

    /// <summary>The certificate <see cref="ForTlsSrp"/> was given; <see langword="null"/> when none was.</summary>
    internal TlsSrpServerCertificate? TlsSrpCertificate { get; }

    /// <summary>
    /// Whether every handshake requires a client certificate (ADR-0010, section 5); never under TLS-SRP.
    /// </summary>
    public bool RequiresClientCertificate => clientCertificateVerifier is not null;

    /// <summary>
    /// The TLS versions every handshake accepts (ADR-0006, section 4); TLS 1.2 and TLS 1.3
    /// unless set. TLS-SRP ignores it: it is TLS 1.2 only.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public TlsVersionRange AcceptedVersions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = TlsVersionRange.Default;

    /// <summary>
    /// The ECH configurations every handshake serves, most preferred first, each with its private key (ADR-0240);
    /// empty unless set. With any, a ClientHello that carries <c>encrypted_client_hello</c> and offers TLS 1.3 is served
    /// by the hand-built <see cref="Surl.Tls13Stream.Tls13ServerStream"/> on every platform. TLS-SRP ignores them.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public IReadOnlyList<Tls13.EchServerKey> EchKeys
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = [];

    /// <summary>
    /// Disposes the re-imported serving certificate, if any, and hands back the leases on its intermediates, so the
    /// entries Surl added to the user's intermediate store are removed once no running server serves them
    /// (ADR-0208, ADR-0238); ones the user had stay. A store that refuses the removal never makes this throw.
    /// Calling it twice is harmless.
    /// </summary>
    public void Dispose()
    {
        servingCertificate?.Dispose();
        if (intermediateStoreLeases is not null && !released)
        {
            released = true;
            intermediateStoreLeases.Release(leasedIntermediates);
        }
    }

    /// <summary>
    /// A new <see cref="ClientCertificateCheck"/> for one handshake, or <see langword="null"/> when
    /// no client certificate is required.
    /// </summary>
    internal ClientCertificateCheck? CreateClientCertificateCheck() =>
        clientCertificateVerifier is null ? null : new ClientCertificateCheck(clientCertificateVerifier);

    /// <summary>
    /// Whether the hand-built TLS 1.3 stream may serve a handshake under these settings (ADR-0157,
    /// decisions 1 and 3): they serve a certificate and accept TLS 1.3. A client certificate no longer rules it out: the stream
    /// requests and verifies one itself (ADR-0157 amendment 1).
    /// </summary>
    internal bool CanServeTls13Stream =>
        servingCertificate is not null
        && AcceptedVersions.AcceptedProtocols.HasFlag(SslProtocols.Tls13);

    /// <summary>
    /// The options for one hand-built TLS 1.3 handshake: the serving certificate and its
    /// intermediates in DER, the serving certificate's key, the ALPN protocol names, the <see cref="EchKeys"/> and, with --cacert,
    /// the client-certificate chain verification (<see cref="ClientCertificateCheck.IsChainTrusted"/>). Only when
    /// <see cref="CanServeTls13Stream"/>.
    /// </summary>
    /// <param name="applicationProtocols">The ALPN protocol IDs offered; empty offers none.</param>
    /// <param name="certificateKey">The key the handshake signs with; the caller disposes it.</param>
    /// <param name="clientCertificateCheck">The handshake's own check, which keeps why it refused; a new one when <see langword="null"/>.</param>
    /// <returns>Fresh options.</returns>
    internal Tls13.TlsServerHandshakeOptions CreateTls13Options(
        IReadOnlyList<SslApplicationProtocol> applicationProtocols, out AsymmetricAlgorithm certificateKey, ClientCertificateCheck? clientCertificateCheck = null)
    {
        var check = clientCertificateCheck ?? CreateClientCertificateCheck();
        var certificate = servingCertificate!;
        certificateKey = (AsymmetricAlgorithm?)certificate.GetRSAPrivateKey() ?? certificate.GetECDsaPrivateKey()!;

        return new Tls13.TlsServerHandshakeOptions
        {
            CertificateChain = [certificate.RawData, .. intermediateCertificateChain],
            CertificateKey = certificateKey,
            ApplicationProtocols = [.. applicationProtocols.Select(protocol => protocol.ToString())],
            EchKeys = EchKeys,
            TrustsClientCertificateChain = check is null ? null : check.IsChainTrusted,
        };
    }

    /// <summary>
    /// The options for one server handshake: the certificate context, the ALPN protocol IDs
    /// offered, client-certificate verification when it is on, the <see cref="AcceptedVersions"/>,
    /// and renegotiation refused (ADR-0006, section 4: client-initiated renegotiation is a
    /// CPU-exhaustion lever). Cipher suites are the operating system's defaults, so
    /// <see cref="SslServerAuthenticationOptions.CipherSuitesPolicy"/> is never set. Only for
    /// settings that serve a certificate.
    /// </summary>
    /// <param name="applicationProtocols">The ALPN protocol IDs offered; empty offers none.</param>
    /// <param name="clientCertificateCheck">The handshake's own check, which keeps why it refused; a new one when <see langword="null"/>.</param>
    /// <returns>Fresh options, safe to hand to one handshake.</returns>
    internal SslServerAuthenticationOptions CreateAuthenticationOptions(
        IReadOnlyList<SslApplicationProtocol> applicationProtocols, ClientCertificateCheck? clientCertificateCheck = null)
    {
        var check = clientCertificateCheck ?? CreateClientCertificateCheck();

        return new()
        {
            ServerCertificateContext = certificateContext,
            ApplicationProtocols = applicationProtocols.Count == 0 ? null : [.. applicationProtocols],
            ClientCertificateRequired = RequiresClientCertificate,
            RemoteCertificateValidationCallback = check is null ? null : check.Validate,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            EnabledSslProtocols = AcceptedVersions.AcceptedProtocols,
            AllowRenegotiation = false,
        };
    }
}
