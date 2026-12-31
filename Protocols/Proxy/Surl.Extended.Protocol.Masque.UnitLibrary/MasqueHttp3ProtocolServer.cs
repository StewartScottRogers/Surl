using System.Security.Cryptography;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Serves the MASQUE proxy (ADR-0216) on the UDP port of a <c>masque</c> listen URL: each datagram flow is one QUIC
/// connection, run by a <see cref="QuicDatagramFlowServer"/> offering <c>h3</c> with the server certificate and handing the
/// connection to a <see cref="MasqueApplicationProtocol"/>. This is the HTTP/3 over QUIC half; the TCP half, TLS with an HTTP/1.1 Upgrade on the same port, is
/// <see cref="MasqueUpgradeProtocolServer"/>.
/// </summary>
/// <remarks>
/// The URI templates are served under the listen URL's path (empty or <c>/</c> for the root). QUIC's
/// <c>max_idle_timeout</c> is the <c>--idle-timeout</c> it is given, <c>max_datagram_frame_size</c> is
/// <see cref="MasqueApplicationProtocol.MaxDatagramFrameSize"/>, and the TLS handshake must complete within the exchange's head
/// timeout. A flow past a connection limit is refused as <see cref="QuicConnectionRefusal"/> refuses it: one Initial packet
/// holding <c>CONNECTION_CLOSE</c> <c>CONNECTION_REFUSED</c> for a version 1 Initial, and no bytes for any other first datagram.
/// A flow a <c>close=graceful</c> drop fault cuts ends with the QUIC <c>CONNECTION_CLOSE</c> <c>NO_ERROR</c> of type
/// <c>0x1c</c>, which <c>Surl.Quic</c> sends.
/// </remarks>
public sealed class MasqueHttp3ProtocolServer : IGracefulCutDatagramProtocolServer, IDatagramRefusalWriter, IExchangeBytesRedactingServer
{
    /// <summary>The scheme the server answers.</summary>
    public const string Scheme = "masque";

    private static readonly TimeSpan MaxTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly Func<MasqueServerCertificate?> certificateSource;
    private readonly IUdpOriginConnector connector;
    private readonly TimeSpan idleTimeout;
    private readonly MasqueIpSettings? ipSettings;
    private readonly MasqueTunnelListeners? tunnelListeners;

    /// <summary>Creates the server.</summary>
    /// <param name="authenticationPolicy">The policy every request's <c>Proxy-Authorization</c> is judged by.</param>
    /// <param name="certificateSource">
    /// Gives the server certificate when a flow arrives, because the composition makes the certificate after it builds its
    /// servers; <see langword="null"/> means none is served and no flow is answered.
    /// </param>
    /// <param name="connector">Opens the outbound UDP flows; the allowed-target rule is its own.</param>
    /// <param name="idleTimeout">QUIC's <c>max_idle_timeout</c>; zero for none.</param>
    /// <param name="ipSettings">The addresses and routes of a <c>connect-ip</c> tunnel; <see cref="MasqueIpSettings.Default"/> when <see langword="null"/>.</param>
    /// <param name="tunnelListeners">The factory that serves listen URLs on the tunnel address inside the tunnels (BL-2800), built from the same <paramref name="ipSettings"/>; null serves none.</param>
    public MasqueHttp3ProtocolServer(
        IAuthenticationPolicy authenticationPolicy,
        Func<MasqueServerCertificate?> certificateSource,
        IUdpOriginConnector connector,
        TimeSpan idleTimeout,
        MasqueIpSettings? ipSettings = null,
        MasqueTunnelListeners? tunnelListeners = null)
    {
        this.ipSettings = ipSettings;
        this.tunnelListeners = tunnelListeners;
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(certificateSource);
        ArgumentNullException.ThrowIfNull(connector);

        this.authenticationPolicy = authenticationPolicy;
        this.certificateSource = certificateSource;
        this.connector = connector;
        this.idleTimeout = idleTimeout;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly([Scheme]);

    /// <summary>
    /// Creates the redactor of the decrypted-bytes notes of one HTTP/3 connection: it withholds, from request header blocks
    /// and their decoded header text, the value of every field in <see cref="HttpWithheldHeaderNames.All"/> (ADR-0182 decision 7).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new Http3RequestBytesRedactor(HttpWithheldHeaderNames.ApiKeysAndSessionTokens);

    /// <summary>Runs one QUIC connection on <paramref name="flow"/> and serves its MASQUE requests until it ends or the exchange is cancelled.</summary>
    /// <param name="flow">The client's datagrams, one remote endpoint.</param>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <returns>A task that completes once the connection has ended.</returns>
    public async Task ServeAsync(IDatagramFlow flow, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(context);

        if (certificateSource() is not { } certificate)
        {
            return;
        }

        // A timer cannot wait longer than uint.MaxValue - 1 milliseconds, so a longer head timeout is none.
        var headTimeout = context.Limits.HeadTimeout > MaxTimerDelay ? Timeout.InfiniteTimeSpan : context.Limits.HeadTimeout;
        var options = new QuicServerConnectionOptions
        {
            CertificateChain = certificate.Chain,
            CertificateKey = certificate.Key,
            EchKeys = certificate.EchKeys,
            IdleTimeout = idleTimeout,
            HandshakeTimeout = headTimeout == Timeout.InfiniteTimeSpan ? null : headTimeout,
            DecryptedBytes = context.DecryptedBytes,
            MaxDatagramFrameSize = MasqueApplicationProtocol.MaxDatagramFrameSize,
        };
        using var random = RandomNumberGenerator.Create();
        var pathPrefix = context.ListenUrl.Path ?? string.Empty;
        var application = new StartedApplication(new MasqueApplicationProtocol(pathPrefix, authenticationPolicy, connector, context, ipSettings, tunnelListeners));

        // Once the connection is served, cancelling the exchange is the HTTP/3 server's to answer; before then nothing is
        // served, and the flow loop is stopped at once.
        using var stopBeforeServing = new CancellationTokenSource();
        await using var registration = context.CancellationToken.Register(() =>
        {
            if (!application.HasStarted)
            {
                stopBeforeServing.Cancel();
            }
        });
        await new QuicDatagramFlowServer(options, application, context.TimeProvider, random).ServeAsync(flow, stopBeforeServing.Token, context.ShutdownToken);
    }

    /// <summary>
    /// Refuses a flow past a connection limit: a first datagram that is a version 1 Initial gets one Initial packet holding
    /// <c>CONNECTION_CLOSE</c> <c>CONNECTION_REFUSED</c>; any other gets no bytes.
    /// </summary>
    /// <param name="flow">The flow past the limit.</param>
    /// <param name="refusal">Which limit it is past.</param>
    /// <param name="cancellationToken">Cancelled when the engine gives up on the refusal.</param>
    /// <returns>A task that completes when the refusal is sent, or at once when nothing is.</returns>
    public async ValueTask WriteRefusalAsync(IDatagramFlow flow, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);

        using var random = RandomNumberGenerator.Create();
        if (QuicConnectionRefusal.Write(flow.FirstDatagram, random) is { } datagram)
        {
            await flow.SendAsync(datagram, cancellationToken);
        }
    }

    /// <summary>Tells whether the handshake completed and the connection was handed over to be served.</summary>
    private sealed class StartedApplication(IQuicApplicationProtocol inner) : IQuicApplicationProtocol
    {
        private volatile bool hasStarted;

        public bool HasStarted => hasStarted;

        public Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
        {
            hasStarted = true;
            return inner.ServeAsync(connection, cancellationToken);
        }
    }
}
