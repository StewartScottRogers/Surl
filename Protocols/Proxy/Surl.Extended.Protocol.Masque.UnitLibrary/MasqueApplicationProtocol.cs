using System.Net.Security;
using System.Security.Authentication;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The MASQUE proxy on one QUIC connection (ADR-0216): the <see cref="IQuicApplicationProtocol"/> a
/// <see cref="QuicDatagramFlowServer"/> hands each connection to once its handshake has agreed <c>h3</c>. It serves HTTP/3
/// with an <see cref="Http3ConnectionServer"/> that registers <c>connect-udp</c> (RFC 9298) and answers every other request
/// as <see cref="MasqueRequestStreamHandler"/> does. The connection's login is judged by one session of the authentication
/// policy.
/// </summary>
/// <remarks>
/// The server composing it sets <c>QuicServerConnectionOptions.MaxDatagramFrameSize</c> to
/// <see cref="MaxDatagramFrameSize"/> so clients may send QUIC <c>DATAGRAM</c> frames (RFC 9221 section 3); a client that
/// takes or sends none is served over <c>DATAGRAM</c> capsules.
/// </remarks>
public sealed class MasqueApplicationProtocol : IQuicApplicationProtocol
{
    /// <summary>The <c>max_datagram_frame_size</c> transport parameter the server sends (ADR-0216 decision 3; RFC 9221 section 3).</summary>
    public const ulong MaxDatagramFrameSize = 65535;

    private readonly string pathPrefix;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly IUdpOriginConnector connector;
    private readonly ExchangeContext context;
    private readonly MasqueIpSettings ipSettings;
    private readonly MasqueTunnelListeners? tunnelListeners;

    /// <summary>Creates the server.</summary>
    /// <param name="pathPrefix">The listen URL's path, under which the URI templates are served; empty or <c>/</c> for the root.</param>
    /// <param name="authenticationPolicy">The policy every request's <c>Proxy-Authorization</c> is judged by: <c>--proxy-user</c> and <c>--proxy-user-file</c>.</param>
    /// <param name="connector">Opens the outbound UDP flows; the allowed-target rule is its own.</param>
    /// <param name="context">The exchange: its clock, limits, log, events and cancellation.</param>
    /// <param name="ipSettings">The addresses and routes of a <c>connect-ip</c> tunnel; <see cref="MasqueIpSettings.Default"/> when <see langword="null"/>.</param>
    /// <param name="tunnelListeners">Serves the listen URLs whose host is the tunnel address to TCP connections inside a connect-ip tunnel (BL-2800); null serves none. Built from the same settings.</param>
    public MasqueApplicationProtocol(
        string pathPrefix,
        IAuthenticationPolicy authenticationPolicy,
        IUdpOriginConnector connector,
        ExchangeContext context,
        MasqueIpSettings? ipSettings = null,
        MasqueTunnelListeners? tunnelListeners = null)
    {
        this.tunnelListeners = tunnelListeners;
        this.ipSettings = ipSettings ?? MasqueIpSettings.Default;
        this.pathPrefix = pathPrefix ?? throw new ArgumentNullException(nameof(pathPrefix));
        this.authenticationPolicy = authenticationPolicy ?? throw new ArgumentNullException(nameof(authenticationPolicy));
        this.connector = connector ?? throw new ArgumentNullException(nameof(connector));
        this.context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        // QUIC is always TLS 1.3 (ADR-0082); Surl.Tls13 numbers its cipher suites by their IANA values, as TlsCipherSuite does.
        var tlsSession = new TlsSession(
            SslProtocols.Tls13, (TlsCipherSuite)(ushort)connection.CipherSuite, connection.ApplicationProtocol, connection.ServerName, ClientCertificate: null)
        {
            EchOutcome = connection.EchOutcome,
            EchOuterServerName = connection.EchOuterServerName,
        };
        var authentication = new MasqueProxyAuthentication(authenticationPolicy.StartHttpConnection(tlsSession, LoginExchange.Of(context)), context.CancellationToken);
        var judge = new MasqueRequestJudge(authentication, pathPrefix);
        var options = new Http3ServerOptions { ExtendedConnectHandlers = [new MasqueConnectUdpHandler(judge, connector, context), new MasqueConnectIpHandler(judge, connector, ipSettings, context, tunnelListeners)] };
        return new Http3ConnectionServer(new MasqueRequestStreamHandler(judge), options, context).ServeAsync(connection, cancellationToken);
    }
}
