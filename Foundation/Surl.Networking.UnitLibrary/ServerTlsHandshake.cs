using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Surl.Protocol.Abstractions;
using Surl.Tls13Stream;
using Surl.TlsSrp;
using Tls13AlertException = Surl.Tls13.TlsAlertException;

namespace Surl.Networking;

/// <summary>
/// Runs the server side of a TLS handshake over a connection's stream for one listener or
/// data-connection opener (ADR-0010, sections 1, 4 and 5), under the <see cref="ServerTlsSettings"/>
/// and with the ALPN protocol IDs it was created with.
/// </summary>
internal sealed class ServerTlsHandshake
{
    private readonly ServerTlsSettings settings;
    private readonly ITls13Support tls13Support;

    /// <summary>
    /// Creates the handshake for a listener or data-connection opener.
    /// </summary>
    /// <param name="settings">The TLS settings the handshake runs under.</param>
    /// <param name="applicationProtocols">The ALPN protocol IDs offered; empty offers none.</param>
    /// <param name="tls13Support">Says whether <see cref="SslStream"/> can serve TLS 1.3; the platform's answer when <see langword="null"/>.</param>
    public ServerTlsHandshake(ServerTlsSettings settings, IReadOnlyList<SslApplicationProtocol> applicationProtocols, ITls13Support? tls13Support = null)
    {
        this.settings = settings;
        this.tls13Support = tls13Support ?? new PlatformTls13Support();
        ApplicationProtocols = applicationProtocols;
    }

    /// <summary>
    /// The ALPN protocol IDs this listener offers.
    /// </summary>
    public IReadOnlyList<SslApplicationProtocol> ApplicationProtocols { get; }

    /// <summary>
    /// The handshake for a listener on <paramref name="listenUrl"/>, or <see langword="null"/>
    /// when <paramref name="settings"/> is <see langword="null"/>.
    /// </summary>
    /// <param name="settings">The listener's TLS settings, or <see langword="null"/> for none.</param>
    /// <param name="listenUrl">The listener's listen URL; its scheme, and whether it is a proxy's, pick the ALPN protocol IDs.</param>
    /// <returns>The handshake, or <see langword="null"/>.</returns>
    public static ServerTlsHandshake? ForListener(ServerTlsSettings? settings, ListenUrl listenUrl) =>
        settings is null ? null : new ServerTlsHandshake(settings, TlsApplicationProtocols.ForListener(listenUrl));

    /// <summary>
    /// Runs the handshake over <paramref name="transport"/> by one of three paths, chosen in this
    /// order. A failed handshake leaves the transport open. Every path but TLS-SRP reads the first
    /// record before choosing, which is also how the session's ECH outcome is known.
    /// <list type="number">
    /// <item><description>TLS-SRP, through <see cref="TlsSrpServer"/>, when the settings carry
    /// <see cref="ServerTlsSettings.TlsSrpAccounts"/> (ADR-0122 decision 5).</description></item>
    /// <item><description>The hand-built TLS 1.3 stream, <see cref="Tls13ServerStream"/>, only when
    /// the settings serve a certificate and accept TLS 1.3, and either of two things holds.
    /// With <see cref="ServerTlsSettings.EchKeys"/> set, this stream serves a
    /// ClientHello that carries <c>encrypted_client_hello</c> and offers TLS 1.3, on every platform
    /// (ADR-0240 decision 8). Where <see cref="ITls13Support"/> says <see cref="SslStream"/> has no
    /// TLS 1.3 server (ADR-0157 decision 1 and amendment 1), it serves a ClientHello that offers TLS 1.3
    /// and nothing lower; when the lowest accepted version is TLS 1.3, it serves every ClientHello that
    /// offers TLS 1.3, and a parsed one that does not is refused with a fatal <c>protocol_version</c>
    /// alert.</description></item>
    /// <item><description><see cref="SslStream"/> for every other handshake: any other ClientHello not
    /// refused above and any bytes that do not parse as one whole ClientHello record; the bytes read
    /// are replayed to it.</description></item>
    /// </list>
    /// </summary>
    /// <param name="transport">The connection's plaintext stream.</param>
    /// <param name="cancellationToken">Cuts the handshake off.</param>
    /// <param name="loginJudge">
    /// Asked and told about a TLS-SRP login once the client's <c>Finished</c> verifies (ADR-0165);
    /// an <see cref="SslStream"/> or TLS 1.3 handshake never calls it. <see langword="null"/> for none.
    /// </param>
    /// <returns>
    /// The secured stream - a <see cref="TlsSrpStream"/>, a <see cref="Tls13ServerStream"/> or an
    /// <see cref="SslStream"/> - which the caller disposes before the transport, and the negotiated
    /// session.
    /// </returns>
    /// <exception cref="TlsHandshakeException">
    /// The handshake failed: an alert, a rejected client certificate, the peer closing, or a
    /// ClientHello refused for not offering TLS 1.3. Its
    /// <see cref="TlsHandshakeException.OperatorReason"/> says which.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the handshake off.</exception>
    public Task<(Stream Stream, TlsSession Session)> AuthenticateAsync(
        Stream transport, CancellationToken cancellationToken, ITlsLoginJudge? loginJudge = null) =>
        settings.TlsSrpAccounts is { } accounts
            ? AuthenticateTlsSrpAsync(
                new TlsSrpServer(
                    accounts,
                    settings.TlsSrpRandom!,
                    settings.TlsSrpCertificate,
                    loginJudge is null ? null : new TlsSrpLoginJudgeAdapter(loginJudge)),
                transport,
                cancellationToken)
            : AuthenticateByClientHelloAsync(transport, cancellationToken);

    private static async Task<(Stream Stream, TlsSession Session)> AuthenticateTlsSrpAsync(
        TlsSrpServer server, Stream transport, CancellationToken cancellationToken)
    {
        try
        {
            var session = await server.AuthenticateAsync(transport, cancellationToken);

            return (session.Stream, SessionOf(session));
        }
        catch (Exception exception) when (exception is TlsAlertException or IOException)
        {
            throw new TlsHandshakeException("The TLS handshake failed.", exception, CauseOf(exception));
        }
    }

    // ADR-0157 decision 1 and amendment 1, ADR-0240 decisions 8 and 9: the first record is read and the
    // handshake goes one of three ways, the hand-built stream only when the settings can serve it:
    // - with ECH keys, the hand-built stream serves a ClientHello that offers ECH and TLS 1.3;
    //   where SslStream has no TLS 1.3 server it also serves one that offers TLS 1.3 and nothing lower
    //   and, on a listener limited to TLS 1.3, every ClientHello that offers TLS 1.3;
    // - there, on a listener limited to TLS 1.3, a parsed ClientHello that does not offer TLS 1.3 is
    //   refused with a fatal protocol_version alert;
    // - SslStream gets every other ClientHello, and any bytes that do not parse as one whole
    //   ClientHello record, with the bytes read replayed.
    private async Task<(Stream Stream, TlsSession Session)> AuthenticateByClientHelloAsync(
        Stream transport, CancellationToken cancellationToken)
    {
        ClientHelloPeek peek;

        try
        {
            peek = await ClientHelloPeek.ReadAsync(transport, cancellationToken);
        }
        catch (IOException exception)
        {
            throw new TlsHandshakeException("The first TLS record could not be read.", exception, $"The first TLS record could not be read. {CauseOf(exception)}");
        }

        // ADR-0157 amendment 1: a listener limited to TLS 1.3 serves every hello that lists TLS 1.3.
        var lacksTls13 = settings.CanServeTls13Stream && tls13Support.SslStreamLacksTls13Server;
        var tls13Only = lacksTls13 && settings.AcceptedVersions.Lowest == SslProtocols.Tls13;
        if (tls13Only && peek.ClientHello is not null && !peek.OffersTls13)
        {
            throw await WriteProtocolVersionAlertAsync(transport, cancellationToken);
        }

        if (IsForHandBuiltStream(peek, lacksTls13, tls13Only))
        {
            return await AuthenticateTls13Async(transport, peek, cancellationToken);
        }

        var (stream, session) = await AuthenticateSslStreamAsync(new ReplayedPrefixStream(peek.BytesRead, transport), cancellationToken);

        // SslStream has no ECH: an offer it was given is one that was not accepted.
        return (stream, peek.OffersEch ? session with { EchOutcome = TlsEchOutcome.Rejected } : session);
    }

    private bool IsForHandBuiltStream(ClientHelloPeek peek, bool lacksTls13, bool tls13Only) =>
        (settings.CanServeTls13Stream && settings.EchKeys.Count > 0 && peek.OffersEch && peek.OffersTls13)
        || (lacksTls13 && peek.OffersOnlyTls13)
        || (tls13Only && peek.OffersTls13);

    // RFC 8446 section 4.2.1: a TLS 1.3-only server answers a hello without TLS 1.3 with a fatal protocol_version alert.
    // Writes the alert and returns the refusal for the caller to throw, so the throw is visible at the call site.
    private static async Task<TlsHandshakeException> WriteProtocolVersionAlertAsync(Stream transport, CancellationToken cancellationToken)
    {
        byte[] alert = [21, 3, 3, 0, 2, 2, 70];

        try
        {
            await transport.WriteAsync(alert, cancellationToken);
            await transport.FlushAsync(cancellationToken);
        }
        catch (IOException)
        {
            // The peer is gone; the refusal below is the same.
        }

        return new TlsHandshakeException("The client offers no TLS version this listener accepts (TLS 1.3 only).", null);
    }

    private async Task<(Stream Stream, TlsSession Session)> AuthenticateTls13Async(
        Stream transport, ClientHelloPeek peek, CancellationToken cancellationToken)
    {
        var clientCertificateCheck = settings.CreateClientCertificateCheck();
        var options = settings.CreateTls13Options(ApplicationProtocols, out var certificateKey, clientCertificateCheck);
        using var random = RandomNumberGenerator.Create();

        try
        {
            var stream = await Tls13ServerStream.AcceptAsync(transport, options, random, peek.BytesRead, cancellationToken);

            return (stream, WithEchOutcome(SessionOf(stream), stream, peek));
        }
        catch (Exception exception) when (exception is Tls13AlertException or IOException)
        {
            // The hand-built handshake refuses an empty Certificate before it asks the check.
            var missing = exception is Tls13AlertException { Alert: Tls13.TlsAlert.CertificateRequired } ? ClientCertificateCheck.NoneSent : null;

            throw new TlsHandshakeException("The TLS 1.3 handshake failed.", exception, clientCertificateCheck?.Refusal ?? missing ?? CauseOf(exception));
        }
        finally
        {
            certificateKey.Dispose();
        }
    }

    private async Task<(Stream Stream, TlsSession Session)> AuthenticateSslStreamAsync(Stream transport, CancellationToken cancellationToken)
    {
        var sslStream = new SslStream(transport, leaveInnerStreamOpen: true);
        var clientCertificateCheck = settings.CreateClientCertificateCheck();
        var succeeded = false;

        try
        {
            await sslStream.AuthenticateAsServerAsync(settings.CreateAuthenticationOptions(ApplicationProtocols, clientCertificateCheck), cancellationToken);
            succeeded = true;

            return (sslStream, SessionOf(sslStream));
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
            // SslStream reports a certificate surl refused in the platform's words; surl's own verdict says which it was.
            throw new TlsHandshakeException("The TLS handshake failed.", exception, clientCertificateCheck?.Refusal ?? CauseOf(exception));
        }
        finally
        {
            // Releases the TLS state only; the transport was left open on purpose.
            if (!succeeded)
            {
                sslStream.Dispose();
            }
        }
    }

    // The innermost message is the one that says what went wrong: SslStream's own is often only
    // "Authentication failed, see inner exception.". It goes to the operator's log alone (ADR-0207, Amendment 5).
    private static string CauseOf(Exception failure)
    {
        Exception cause = failure.GetBaseException();

        return cause.Message;
    }

    // The Tls13 library's suite numbers are IANA's, as TlsCipherSuite's are.
    private static TlsSession SessionOf(Tls13ServerStream stream) =>
        new(SslProtocols.Tls13, (System.Net.Security.TlsCipherSuite)(ushort)stream.CipherSuite, stream.ApplicationProtocol, stream.ClientHello.ServerName, ClientCertificateOf(stream));

    // An accepted offer is the one case where the stream went on with a ClientHelloInner, which carries
    // encrypted_client_hello of type inner (RFC 9849 section 5); peek holds the outer hello as it came.
    // Without keys the extension is not judged, so any offer is rejected.
    private TlsSession WithEchOutcome(TlsSession session, Tls13ServerStream stream, ClientHelloPeek peek)
    {
        if (!peek.OffersEch)
        {
            return session;
        }

        return settings.EchKeys.Count > 0 && CarriesInnerEch(stream.ClientHello)
            ? session with { EchOutcome = TlsEchOutcome.Accepted, EchOuterServerName = peek.ClientHello!.ServerName }
            : session with { EchOutcome = TlsEchOutcome.Rejected };
    }

    private static bool CarriesInnerEch(Tls13.ClientHello hello) =>
        hello.Extensions.Any(extension =>
            extension.Type == Tls13.TlsExtensionType.EncryptedClientHello
            && Tls13.EchClientHelloExtension.Read(extension.Data.Span).Outer is null);

    // The stream verified the chain before the handshake finished; the session keeps the client's own certificate.
    private static X509Certificate2? ClientCertificateOf(Tls13ServerStream stream) =>
        stream.ClientCertificateChain is { } chain ? X509CertificateLoader.LoadCertificate(chain[0].Span) : null;

    private static TlsSession SessionOf(SslStream sslStream) =>
        new(
            sslStream.SslProtocol,
            sslStream.NegotiatedCipherSuite,
            ApplicationProtocolOf(sslStream.NegotiatedApplicationProtocol),
            string.IsNullOrEmpty(sslStream.TargetHostName) ? null : sslStream.TargetHostName,
            CopyOf(sslStream.RemoteCertificate));

    // RFC 5054's suite numbers are IANA's, as TlsCipherSuite's are.
    private static TlsSession SessionOf(TlsSrpSession session) =>
        new(SslProtocols.Tls12, (System.Net.Security.TlsCipherSuite)(ushort)session.CipherSuite, session.ApplicationProtocol, session.ServerName, null)
        {
            SrpUserName = session.UserName,
        };

    private static string? ApplicationProtocolOf(SslApplicationProtocol negotiated) =>
        negotiated.Protocol.IsEmpty ? null : negotiated.ToString();

    // SslStream disposes its remote certificate with itself; the session keeps its own copy.
    private static X509Certificate2? CopyOf(X509Certificate? certificate) =>
        certificate is null ? null : X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
}
