using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Cli;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Tls13;
using Surl.TlsSrp;

namespace Surl.Composition;

/// <summary>
/// One server start's server-side TLS settings as the command line asks for them (ADR-0010,
/// section 3; ADR-0020; ADR-0032, section 10; ADR-0122 decision 5): none only when no listen URL
/// needs TLS (<see cref="Compose"/> says which do); otherwise, under TLS-SRP,
/// <see cref="ServerTlsSettings.ForTlsSrp"/>'s settings, which carry a certificate only with
/// <c>--cert</c> or <c>--self-signed</c>, and else the <c>--cert</c> certificate, or a throwaway one
/// with <c>--self-signed</c>, with the <c>--cacert</c> trust anchors, the accepted TLS versions and the
/// ECH keys of <c>--ech-key</c> or <c>--throwaway-ech-key</c> (ADR-0240). The throwaway certificate
/// names every served ECH <c>public_name</c> beside the listen hosts, and a <c>--cert</c> certificate
/// that does not cover one is warned about at start (ADR-0240 decision 6).
/// It owns every certificate it loaded or made, and disposing it disposes them.
/// </summary>
public sealed class ServerTlsComposition : IDisposable
{
    private readonly IReadOnlyList<IDisposable> owned;

    private ServerTlsComposition(
        ServerTlsSettings? settings, string? throwawayCertificateFingerprint, QuicServerCertificate? quicCertificate, IReadOnlyList<IDisposable> owned,
        string? throwawayCertificatePem = null,
        IReadOnlyList<X509Certificate2>? clientTrustAnchors = null, IReadOnlyList<string>? srpGroupIndexesOutsideRfc5054 = null)
    {
        ClientTrustAnchors = clientTrustAnchors ?? [];
        SrpGroupIndexesOutsideRfc5054 = srpGroupIndexesOutsideRfc5054 ?? [];
        Settings = settings;
        QuicCertificate = quicCertificate;
        ThrowawayCertificateFingerprint = throwawayCertificateFingerprint;
        ThrowawayCertificatePem = throwawayCertificatePem;
        this.owned = owned;
    }

    /// <summary>The served ECH public names the <c>--cert</c> certificate does not cover, each once (ADR-0240 decision 6).</summary>
    private IReadOnlyList<string> EchPublicNamesNotCovered { get; init; } = [];

    /// <summary>
    /// The listen URL schemes whose server can upgrade a plaintext connection to TLS in the
    /// middle of it (SMTP's <c>STARTTLS</c>, ADR-0053 decision 5; IMAP's <c>STARTTLS</c>, ADR-0055
    /// decision 11; POP3's <c>STLS</c>, ADR-0056 decision 8; FTP's <c>AUTH TLS</c>, ADR-0052
    /// decision 5; LDAP's <c>StartTLS</c>, ADR-0072 decision 5; the extended AMQP 1.0 container's
    /// TLS header on <c>amqp1</c>, ADR-0107 decision 1; XMPP's <c>STARTTLS</c>, ADR-0114 decision 2), which it does only when
    /// <see cref="IsTlsUpgradeAvailable"/>: a certificate is configured or TLS-SRP is served.
    /// </summary>
    private static readonly HashSet<string> UpgradableSchemes = new(StringComparer.OrdinalIgnoreCase) { "amqp1", "ftp", "imap", "ldap", "pop3", "smtp", "xmpp" };

    /// <summary>
    /// The listen URL schemes that require a certificate whatever the options, as a scheme TLS from
    /// the first byte does, though <see cref="TlsSchemes"/> does not list them: the extended
    /// <c>natss</c>, which starts in plain text and requires TLS before <c>CONNECT</c> (ADR-0113
    /// decision 6), and the extended <c>webtransport</c> and <c>masque</c>, which are UDP and QUIC, whose TLS 1.3 needs a
    /// certificate from its first packet (BL-461, BL-2690). <see cref="RequiresCertificate"/> adds
    /// <c>coaps</c> and <c>xmpp</c>, which require one only under some options, and under TLS-SRP
    /// <see cref="IsSecuredByTlsSrp"/> lifts the requirement from a TCP listener.
    /// </summary>
    private static readonly HashSet<string> UpgradeRequiredSchemes = new(StringComparer.OrdinalIgnoreCase) { "natss", WebTransportScheme, MasqueScheme };

    private const string WebTransportScheme = "webtransport";

    private const string MasqueScheme = "masque";

    private const string CoapsScheme = "coaps";

    private const string XmppScheme = "xmpp";

    /// <summary>
    /// The settings every listener secures its connections with, or <see langword="null"/>
    /// only when no listen URL needs TLS (<see cref="Compose"/> says which do).
    /// </summary>
    public ServerTlsSettings? Settings { get; }

    /// <summary>
    /// The throwaway certificate's SHA-256 fingerprint when one is served, for the verbose
    /// note; <see langword="null"/> when <c>--cert</c> was given or no TLS is served.
    /// </summary>
    public string? ThrowawayCertificateFingerprint { get; }

    /// <summary>
    /// The throwaway certificate as PEM, the public certificate only and never its key, when one is served;
    /// <see langword="null"/> when <c>--cert</c> was given or no TLS is served.
    /// </summary>
    public string? ThrowawayCertificatePem { get; }

    /// <summary>
    /// The same certificate as QUIC's TLS 1.3 and <c>coaps</c>' DTLS serve it, with <c>--http3</c>
    /// (ADR-0082, decision 6) or a <c>webtransport</c>, <c>masque</c>, <c>coaps</c> or DNS over QUIC listen URL,
    /// under TLS-SRP too (ADR-0122 Amendment 5); <see langword="null"/> otherwise, and when no
    /// certificate is served.
    /// </summary>
    public QuicServerCertificate? QuicCertificate { get; }

    /// <summary>
    /// The <c>--cacert</c> anchors a client certificate must chain to on the <c>coaps</c> server's DTLS
    /// handshake and on the HTTP/3 server's (<c>--http3</c>) QUIC handshake; the TCP listeners get the
    /// same anchors through <see cref="Settings"/>. None when <c>--cacert</c> is not given, when no
    /// listen URL needs TLS, and under TLS-SRP, which never reads it.
    /// </summary>
    public IReadOnlyList<X509Certificate2> ClientTrustAnchors { get; }

    /// <summary>
    /// The <c>--srp-groups</c> indexes whose group is not one of RFC 5054 Appendix A's, in file order
    /// (ADR-0122 decision 4); empty when TLS-SRP is not served or every group is Appendix A's.
    /// </summary>
    public IReadOnlyList<string> SrpGroupIndexesOutsideRfc5054 { get; }

    /// <summary>
    /// The <c>ECHConfigList</c> the settings serve, in base64 as <c>curl --ech ecl:</c> takes it (ADR-0240
    /// decision 4); <see langword="null"/> without <c>--ech-key</c> or <c>--throwaway-ech-key</c>, and when no
    /// listen URL needs TLS.
    /// </summary>
    public string? EchConfigListBase64 => EchKeyComposition.ConfigListBase64(Settings?.EchKeys ?? []);

    /// <summary>
    /// Writes, from the info level up, the <c>ECHConfigList</c> served and the first configuration's public
    /// name (ADR-0240 decision 4), and one warning for each served public name the <c>--cert</c> certificate does not
    /// cover (ADR-0240 decision 6); then ADR-0122 decision 4's note, once per <c>--srp-groups</c> group outside
    /// RFC 5054 Appendix A, from the verbose level up: OpenSSL's client, which upstream curl uses for TLS-SRP,
    /// refuses such a group, so a login against it fails however right the password is.
    /// </summary>
    /// <param name="logLevel">The log level.</param>
    /// <param name="log">The log stream.</param>
    public void WriteStartLines(LogLevel logLevel, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (logLevel >= LogLevel.Info && EchConfigListBase64 is { } echConfigList)
        {
            log.WriteLine($"surl: ECH configuration list (public name {Settings!.EchKeys[0].Config.Contents!.PublicName}): {echConfigList}");
        }

        if (logLevel >= LogLevel.Info)
        {
            WriteUncoveredEchPublicNameWarnings(log);
        }

        if (logLevel < LogLevel.Verbose)
        {
            return;
        }

        foreach (var index in SrpGroupIndexesOutsideRfc5054)
        {
            log.WriteLine($"* --srp-groups: the group with index {index} is not one of RFC 5054 Appendix A's; OpenSSL's client refuses it");
        }
    }

    // A client whose ECH offer is rejected verifies the certificate for the public name (RFC 9849 section 6.1.6).
    private void WriteUncoveredEchPublicNameWarnings(TextWriter log)
    {
        foreach (var publicName in EchPublicNamesNotCovered)
        {
            log.WriteLine($"surl: warning: the --cert certificate does not cover the ECH public name {publicName}; a client whose ECH offer is rejected will refuse it");
        }
    }

    private static IEnumerable<string> EchPublicNamesOf(IReadOnlyList<EchServerKey> echKeys) =>
        echKeys.Select(key => key.Config.Contents!.PublicName).Distinct(StringComparer.OrdinalIgnoreCase);

    // A key file's public_name is any bytes; a certificate can name, and a client can verify, only an ASCII host name
    // that is not an address (RFC 9849 section 6.1.7).
    private static bool IsDnsName(string publicName) =>
        Ascii.IsValid(publicName) && Uri.CheckHostName(publicName) == UriHostNameType.Dns;

    /// <summary>
    /// Finds the first listen URL, in command-line order, that requires a certificate and has none
    /// to serve because neither <c>--cert</c> nor <c>--self-signed</c> was given (ADR-0032, section
    /// 10). A listen URL requires one when it is TLS from the first byte
    /// (<see cref="ListenUrl.IsImplicitTls"/>); when it is <c>natss</c> (ADR-0113 decision 6) or
    /// <c>webtransport</c> (BL-461) or <c>masque</c> (BL-2690); when it is <c>coaps</c> and there is neither a <c>--user</c>
    /// account nor a <c>--user-file</c> to give a pre-shared key (ADR-0087 decision 3); or when it is
    /// <c>xmpp</c> and neither <c>--allow-plaintext-auth</c> nor <c>--allow-anonymous</c> is given
    /// (ADR-0114 decision 2). Under TLS-SRP, which secures the TCP listeners without a certificate,
    /// only a <c>webtransport</c>, <c>masque</c>, <c>coaps</c> (requiring one as above) or DNS over QUIC listen URL
    /// can be that one (ADR-0122 Amendment 5).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>That listen URL, or <see langword="null"/> when every listen URL has what it needs.</returns>
    public static ListenUrl? FindListenUrlWithoutCertificate(SurlCommandLine commandLine) =>
        commandLine.CertificateFile is null && !commandLine.SelfSigned
            ? commandLine.ListenUrls.FirstOrDefault(listenUrl => RequiresCertificate(commandLine, listenUrl) && !IsSecuredByTlsSrp(commandLine, listenUrl))
            : null;

    // Under TLS-SRP every TCP listener is secured without a certificate (ADR-0122 decisions 2 and 5);
    // QUIC (webtransport, masque, DNS over QUIC) and DTLS (coaps) are not TLS-SRP's, so they still need one.
    private static bool IsSecuredByTlsSrp(SurlCommandLine commandLine, ListenUrl listenUrl) =>
        commandLine.ServesTlsSrp && !NeedsQuicCertificate(listenUrl);

    /// <summary>
    /// Whether a server that can upgrade a plaintext connection to TLS offers it: a certificate is
    /// configured, or TLS-SRP is served (ADR-0053 decision 5; ADR-0122 decision 5).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns><see langword="true"/> when either is so.</returns>
    public static bool IsTlsUpgradeAvailable(SurlCommandLine commandLine) =>
        IsCertificateConfigured(commandLine) || commandLine.ServesTlsSrp;

    /// <summary>
    /// Whether a certificate is configured, <c>--cert</c> or <c>--self-signed</c>: one of the two
    /// things that make a server that can upgrade a plaintext connection offer it (ADR-0053,
    /// decision 5), TLS-SRP being the other (<see cref="IsTlsUpgradeAvailable"/>).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns><see langword="true"/> when either is given.</returns>
    public static bool IsCertificateConfigured(SurlCommandLine commandLine) =>
        commandLine.CertificateFile is not null || commandLine.SelfSigned;

    /// <summary>
    /// Reads the TLS option files and builds the settings when a listen URL needs TLS, and
    /// otherwise reads nothing and composes none, as upstream curl reads <c>--cert</c> only for a TLS
    /// transfer. A listen URL needs TLS when it requires a certificate
    /// (<see cref="FindListenUrlWithoutCertificate"/> says which do, TLS-SRP aside); when its server
    /// can upgrade a plaintext connection (<see cref="UpgradableSchemes"/>) and
    /// <see cref="IsTlsUpgradeAvailable"/>; or when it is <c>coaps</c> and
    /// <see cref="IsCertificateConfigured"/>.
    /// Under TLS-SRP it reads the <c>--srp-groups</c> and <c>--srp-verifiers</c> files and the
    /// <c>--cert</c> and <c>--key</c> ones, never <c>--cacert</c>, and makes a throwaway certificate
    /// only with <c>--self-signed</c>. Otherwise it reads the <c>--cacert</c>, <c>--cert</c> and
    /// <c>--key</c> files given, and the <c>--ech-key</c> ones or a throwaway ECH key; without <c>--cert</c> it makes the throwaway certificate, which the
    /// caller allows only with <c>--self-signed</c> (<see cref="FindListenUrlWithoutCertificate"/>).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="timeProvider">Supplies "now" for the throwaway certificate and client-chain verification.</param>
    /// <param name="readFile">Reads a TLS option file's bytes (the <c>ReadStartFile</c> seam); <see langword="null"/> reads the disk.</param>
    /// <param name="createCertificateContext">Makes the served certificate context (see <see cref="ServerTlsSettings"/>); <see langword="null"/> makes the operating system's.</param>
    /// <param name="intermediateStoreLeases">Counts the intermediates put into the user's store across starts in one process (ADR-0208); <see langword="null"/> counts for this start alone.</param>
    /// <returns>The composition, which the caller disposes once serving has ended.</returns>
    /// <exception cref="TlsFileLoadException">A <c>--cert</c>, <c>--key</c>, <c>--cacert</c> or <c>--ech-key</c> file cannot be loaded, or under TLS-SRP the <c>--cert</c> certificate's key is not RSA.</exception>
    /// <exception cref="TlsSrpAccountsException">A <c>--srp-verifiers</c> or <c>--srp-groups</c> file cannot be read or is malformed, or a TLS-SRP user is given twice.</exception>
    public static ServerTlsComposition Compose(
        SurlCommandLine commandLine,
        TimeProvider timeProvider,
        Func<string, byte[]>? readFile = null,
        Func<X509Certificate2, X509Certificate2Collection, SslStreamCertificateContext>? createCertificateContext = null,
        IntermediateStoreLeases? intermediateStoreLeases = null)
    {
        if (!commandLine.ListenUrls.Any(listenUrl => NeedsTls(commandLine, listenUrl)))
        {
            return new ServerTlsComposition(null, null, null, []);
        }

        if (commandLine.ServesTlsSrp)
        {
            return ComposeTlsSrp(commandLine, timeProvider, readFile);
        }

        // Loaded first: the keys own nothing to dispose, so a refusal here leaves nothing behind.
        var echKeys = EchKeyComposition.Compose(commandLine, readFile);

        var trustAnchors = commandLine.CaCertificateFile is { } caCertificateFile
            ? ClientTrustAnchorFileLoader.Load(caCertificateFile, readFile)
            : [];

        try
        {
            return commandLine.CertificateFile is { } certificateFile
                ? ComposeFromFiles(commandLine, certificateFile, trustAnchors, echKeys, timeProvider, readFile, createCertificateContext, intermediateStoreLeases)
                : ComposeWithThrowaway(commandLine, trustAnchors, echKeys, timeProvider);
        }
        catch (TlsFileLoadException)
        {
            DisposeAll(trustAnchors);
            throw;
        }
    }

    private static bool NeedsTls(SurlCommandLine commandLine, ListenUrl listenUrl) =>
        RequiresCertificate(commandLine, listenUrl)
        || (IsTlsUpgradeAvailable(commandLine) && UpgradableSchemes.Contains(listenUrl.Scheme))
        || (IsCertificateConfigured(commandLine) && listenUrl.Scheme == CoapsScheme);

    // TLS-SRP settings (ADR-0122 decisions 4 and 5): the accounts, and one random source for them and
    // every handshake, owned by the composition.
    // With --cert or --self-signed the certificate and its RSA key ride along, for the certificate-signed
    // SRP suites (ADR-0122 decision 6), and QUIC and DTLS listeners serve the same certificate
    // (ADR-0122 Amendment 5).
    private static ServerTlsComposition ComposeTlsSrp(SurlCommandLine commandLine, TimeProvider timeProvider, Func<string, byte[]>? readFile)
    {
        var random = RandomNumberGenerator.Create();
        List<IDisposable> owned = [random];
        try
        {
            var composed = TlsSrpAccountsComposition.Compose(commandLine, random, readFile);
            var (certificate, quicCertificate, fingerprint, pem) = ComposeTlsSrpCertificate(commandLine, timeProvider, readFile, owned);
            return new ServerTlsComposition(
                ServerTlsSettings.ForTlsSrp(composed.Accounts, random, certificate), fingerprint, quicCertificate, owned, pem, null, composed.GroupIndexesOutsideRfc5054);
        }
        catch (Exception failure) when (failure is TlsSrpAccountsException or TlsFileLoadException)
        {
            DisposeAll(owned);
            throw;
        }
    }

    private static (TlsSrpServerCertificate? Certificate, QuicServerCertificate? QuicCertificate, string? ThrowawayFingerprint, string? ThrowawayPem) ComposeTlsSrpCertificate(
        SurlCommandLine commandLine, TimeProvider timeProvider, Func<string, byte[]>? readFile, List<IDisposable> owned)
    {
        if (commandLine.CertificateFile is { } certificateFile)
        {
            var loaded = ServerCertificateFileLoader.Load(
                certificateFile,
                MapCertificateFormat(commandLine.CertificateType),
                commandLine.KeyFile,
                MapKeyFormat(commandLine.KeyType),
                commandLine.KeyPassphrase,
                readFile);
            owned.Add(loaded);
            var signing = TlsSrpCertificateOf(loaded.Certificate, loaded.IntermediateCertificates, owned);
            return (signing, ComposeOwnedQuicCertificate(commandLine, loaded.Certificate, loaded.IntermediateCertificates, owned), null, null);
        }

        if (!commandLine.SelfSigned)
        {
            return (null, null, null, null);
        }

        var throwaway = ThrowawayServerCertificate.Create(timeProvider, commandLine.ListenUrls.Select(listenUrl => listenUrl.Host));
        owned.Add(throwaway);
        return (
            TlsSrpCertificateOf(throwaway, [], owned),
            ComposeOwnedQuicCertificate(commandLine, throwaway, [], owned),
            ThrowawayServerCertificate.Sha256FingerprintOf(throwaway),
            throwaway.ExportCertificatePem());
    }

    private static QuicServerCertificate? ComposeOwnedQuicCertificate(
        SurlCommandLine commandLine, X509Certificate2 certificate, IReadOnlyList<X509Certificate2> intermediates, List<IDisposable> owned)
    {
        var quicCertificate = ComposeQuicCertificate(commandLine, certificate, intermediates, []);
        owned.AddRange(OwnedKey(quicCertificate));
        return quicCertificate;
    }

    private static TlsSrpServerCertificate TlsSrpCertificateOf(
        X509Certificate2 certificate, IReadOnlyList<X509Certificate2> intermediates, List<IDisposable> owned)
    {
        var key = certificate.GetRSAPrivateKey()
            ?? throw new TlsFileLoadException(
                TlsFileLoadFailure.ServerCertificateUnusable, "TLS-SRP signs with an RSA key; the --cert certificate's key is not RSA", null);
        owned.Add(key);
        return new TlsSrpServerCertificate([certificate.RawData, .. intermediates.Select(intermediate => intermediate.RawData)], key);
    }

    // coaps needs a certificate or an account, whose pre-shared key it can handshake with (ADR-0087 decision 3).
    // xmpp needs one unless --allow-plaintext-auth or --allow-anonymous lets a login succeed without TLS (ADR-0114 decision 2).
    private static bool RequiresCertificate(SurlCommandLine commandLine, ListenUrl listenUrl) =>
        listenUrl.IsImplicitTls
        || UpgradeRequiredSchemes.Contains(listenUrl.Scheme)
        || (listenUrl.Scheme == CoapsScheme && commandLine.Accounts.Count == 0 && commandLine.UserFile is null)
        || (listenUrl.Scheme == XmppScheme && !commandLine.AllowPlaintextAuthentication && !commandLine.AllowAnonymous);

    /// <summary>
    /// Formats the message for a TLS option file that could not be loaded, after the
    /// <c>surl: </c> prefix, and the exit code it ends surl with (ADR-0010 section 3, ADR-0020, ADR-0240 decision 2).
    /// </summary>
    /// <param name="failure">The failure the loader threw.</param>
    /// <param name="caCertificateFile">The <c>--cacert</c> file as given, named by the "does not exist" lines.</param>
    /// <returns>The exit code and the message lines.</returns>
    public static (SurlExitCode ExitCode, string[] Lines) DescribeTlsFileFailure(
        TlsFileLoadException failure, string? caCertificateFile) => failure.Failure switch
        {
            TlsFileLoadFailure.CaCertificateNotFound => (
                SurlExitCode.FailedInit,
                [$"The file '{caCertificateFile}' provided to --cacert does not exist", "option --cacert: is badly used here"]),
            TlsFileLoadFailure.CaCertificateUnreadable => (
                SurlExitCode.CaCertificateBadFile, [$"(77) Could not load the CA certificates: {failure.Message}"]),
            TlsFileLoadFailure.EchKeyUnusable => (
                SurlExitCode.CertificateProblem, [$"(58) Could not load the ECH key: {failure.Message}"]),
            _ => (SurlExitCode.CertificateProblem, [$"(58) Could not load the server certificate: {failure.Message}"]),
        };

    /// <summary>
    /// The <see cref="ServerCertificateFormat"/> a <c>--cert-type</c> word names.
    /// </summary>
    /// <param name="format">The parsed <c>--cert-type</c>.</param>
    /// <returns>The format the certificate loader reads.</returns>
    internal static ServerCertificateFormat MapCertificateFormat(CertificateFileFormat format) => format switch
    {
        CertificateFileFormat.Der => ServerCertificateFormat.Der,
        CertificateFileFormat.Pkcs12 => ServerCertificateFormat.P12,
        _ => ServerCertificateFormat.Pem,
    };

    /// <summary>
    /// The <see cref="ServerKeyFormat"/> a <c>--key-type</c> word names; the command line
    /// allows only <c>PEM</c> and <c>DER</c> there.
    /// </summary>
    /// <param name="format">The parsed <c>--key-type</c>.</param>
    /// <returns>The format the key is read in.</returns>
    internal static ServerKeyFormat MapKeyFormat(CertificateFileFormat format) =>
        format == CertificateFileFormat.Der ? ServerKeyFormat.Der : ServerKeyFormat.Pem;

    /// <summary>
    /// Disposes the settings and every certificate loaded or made for them.
    /// </summary>
    public void Dispose()
    {
        Settings?.Dispose();
        DisposeAll(owned);
    }

    private static ServerTlsComposition ComposeFromFiles(
        SurlCommandLine commandLine,
        string certificateFile,
        IReadOnlyList<X509Certificate2> trustAnchors,
        IReadOnlyList<EchServerKey> echKeys,
        TimeProvider timeProvider,
        Func<string, byte[]>? readFile,
        Func<X509Certificate2, X509Certificate2Collection, SslStreamCertificateContext>? createCertificateContext,
        IntermediateStoreLeases? intermediateStoreLeases)
    {
        var loaded = ServerCertificateFileLoader.Load(
            certificateFile,
            MapCertificateFormat(commandLine.CertificateType),
            commandLine.KeyFile,
            MapKeyFormat(commandLine.KeyType),
            commandLine.KeyPassphrase,
            readFile);
        ServerTlsSettings settings;
        try
        {
            settings = CreateSettings(commandLine, loaded.Certificate, loaded.IntermediateCertificates, trustAnchors, echKeys, timeProvider, createCertificateContext, intermediateStoreLeases);
        }
        catch (CryptographicException failure)
        {
            // The chain could not be built (Windows' chain engine fails on a crowded CA store, ADR-0208): a certificate problem, not a crash.
            loaded.Dispose();
            throw new TlsFileLoadException(
                TlsFileLoadFailure.ServerCertificateUnusable, $"{certificateFile}: {failure.Message}", failure);
        }

        var quicCertificate = ComposeQuicCertificate(commandLine, loaded.Certificate, loaded.IntermediateCertificates, echKeys);

        return new ServerTlsComposition(settings, null, quicCertificate, [loaded, .. trustAnchors, .. OwnedKey(quicCertificate)], null, trustAnchors)
        {
            EchPublicNamesNotCovered = [.. EchPublicNamesOf(echKeys).Where(name => !(IsDnsName(name) && loaded.Certificate.MatchesHostname(name)))],
        };
    }

    private static ServerTlsComposition ComposeWithThrowaway(
        SurlCommandLine commandLine, IReadOnlyList<X509Certificate2> trustAnchors, IReadOnlyList<EchServerKey> echKeys, TimeProvider timeProvider)
    {
        var throwaway = ThrowawayServerCertificate.Create(
            timeProvider, commandLine.ListenUrls.Select(listenUrl => listenUrl.Host).Concat(EchPublicNamesOf(echKeys).Where(IsDnsName)));
        var settings = CreateSettings(commandLine, throwaway, [], trustAnchors, echKeys, timeProvider, null, null);

        var quicCertificate = ComposeQuicCertificate(commandLine, throwaway, [], echKeys);

        return new ServerTlsComposition(
            settings,
            ThrowawayServerCertificate.Sha256FingerprintOf(throwaway),
            quicCertificate,
            [throwaway, .. trustAnchors, .. OwnedKey(quicCertificate)],
            throwaway.ExportCertificatePem(),
            trustAnchors);
    }

    private static QuicServerCertificate? ComposeQuicCertificate(
        SurlCommandLine commandLine,
        X509Certificate2 certificate,
        IReadOnlyList<X509Certificate2> intermediateCertificates,
        IReadOnlyList<EchServerKey> echKeys) =>
        (commandLine.Http3 || commandLine.ListenUrls.Any(NeedsQuicCertificate))
            ? QuicServerCertificate.From(certificate, intermediateCertificates) with { EchKeys = echKeys }
            : null;

    // webtransport, masque (BL-2690), coaps, and the datagram side of dns that is TLS from the first byte (DNS over QUIC, BL-1019).
    private static bool NeedsQuicCertificate(ListenUrl listenUrl) =>
        listenUrl.Scheme is WebTransportScheme or MasqueScheme or CoapsScheme
        || (listenUrl.Scheme == "dns" && listenUrl.IsImplicitTls && listenUrl.OnlyTransport == ListenTransport.Datagrams);

    private static IEnumerable<IDisposable> OwnedKey(QuicServerCertificate? quicCertificate) =>
        quicCertificate is null ? [] : [quicCertificate.Key];

    private static ServerTlsSettings CreateSettings(
        SurlCommandLine commandLine,
        X509Certificate2 certificate,
        IReadOnlyList<X509Certificate2> intermediateCertificates,
        IReadOnlyList<X509Certificate2> trustAnchors,
        IReadOnlyList<EchServerKey> echKeys,
        TimeProvider timeProvider,
        Func<X509Certificate2, X509Certificate2Collection, SslStreamCertificateContext>? createCertificateContext,
        IntermediateStoreLeases? intermediateStoreLeases) =>
        new(certificate, intermediateCertificates, trustAnchors, timeProvider, createCertificateContext, intermediateStoreLeases)
        {
            AcceptedVersions = new TlsVersionRange(commandLine.LowestTlsVersion, commandLine.HighestTlsVersion),
            EchKeys = echKeys,
        };

    private static void DisposeAll(IEnumerable<IDisposable> disposables)
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }
}
