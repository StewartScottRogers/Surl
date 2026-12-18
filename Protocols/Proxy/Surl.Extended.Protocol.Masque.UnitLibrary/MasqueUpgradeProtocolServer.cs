using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Serves the MASQUE proxy (ADR-0216, amendment for BL-2914) to clients that reach it over TCP and TLS with an HTTP/1.1
/// <c>Upgrade</c> (RFC 9298 section 3.3 for <c>connect-udp</c>, RFC 9484 section 4 for <c>connect-ip</c>), on the port the
/// <see cref="MasqueHttp3ProtocolServer"/> serves HTTP/3 on UDP. The connection is TLS from the first byte
/// (<see cref="TlsSchemes"/>); each connection carries one request, which is judged as <see cref="MasqueRequestJudge"/> judges an
/// extended <c>CONNECT</c>, and a tunnel is answered <c>101 Switching Protocols</c> and relayed by the same tunnels the HTTP/3
/// path runs, publishing the same <see cref="MasqueTunnelEvent"/> events.
/// </summary>
/// <remarks>
/// Every HTTP Datagram travels as a <c>DATAGRAM</c> capsule (RFC 9297 section 3.5), because TCP has no datagram frames. A request
/// that is not an upgrade to one of the two protocols is answered like any other the proxy cannot serve, <c>405</c>, after the
/// login, <c>404</c> and <c>400</c> as the HTTP/3 path answers them, and every refusal carries <c>connection: close</c>.
/// </remarks>
public sealed class MasqueUpgradeProtocolServer : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly IUdpOriginConnector connector;
    private readonly MasqueIpSettings ipSettings;
    private readonly MasqueTunnelListeners? tunnelListeners;

    /// <summary>Creates the server.</summary>
    /// <param name="authenticationPolicy">The policy every request's <c>Proxy-Authorization</c> is judged by.</param>
    /// <param name="connector">Opens the outbound UDP flows; the allowed-target rule is its own.</param>
    /// <param name="ipSettings">The addresses and routes of a <c>connect-ip</c> tunnel; <see cref="MasqueIpSettings.Default"/> when <see langword="null"/>.</param>
    /// <param name="tunnelListeners">The factory that serves listen URLs on the tunnel address inside the tunnels; null serves none.</param>
    public MasqueUpgradeProtocolServer(
        IAuthenticationPolicy authenticationPolicy,
        IUdpOriginConnector connector,
        MasqueIpSettings? ipSettings = null,
        MasqueTunnelListeners? tunnelListeners = null)
    {
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(connector);
        this.authenticationPolicy = authenticationPolicy;
        this.connector = connector;
        this.ipSettings = ipSettings ?? MasqueIpSettings.Default;
        this.tunnelListeners = tunnelListeners;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly([MasqueHttp3ProtocolServer.Scheme]);

    /// <summary>
    /// Creates the redactor of the decrypted request heads of one connection: it withholds the value of every field in
    /// <see cref="HttpWithheldHeaderNames.All"/> (ADR-0182 decision 7).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new HttpRequestHeadBytesRedactor(HttpWithheldHeaderNames.ApiKeysAndSessionTokens);

    /// <summary>Reads the request of <paramref name="connection"/>, answers it and relays the tunnel it asks for.</summary>
    /// <param name="connection">The accepted connection, already TLS.</param>
    /// <param name="context">The exchange: its clock, limits, log, events and cancellation.</param>
    /// <returns>A task that completes once the exchange is over.</returns>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);
        return new MasqueUpgradeExchange(connection, context, authenticationPolicy, connector, ipSettings, tunnelListeners).RunAsync();
    }
}
