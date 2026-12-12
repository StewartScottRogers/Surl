using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// The Oblivious HTTP relay the HTTP server hosts (ADR-0215 decision 4; RFC 9458 section 6.2): the path an encapsulated request is posted to,
/// the gateway it is forwarded to and the connector that opens the connection to it. The server constructs no socket; the connector does.
/// </summary>
public sealed class ObliviousRelayEndpoint
{
    /// <summary>How long opening the connection to the gateway, and then waiting for its answer, may each take when no other time is given: 10 seconds.</summary>
    public static readonly TimeSpan DefaultGatewayTimeout = TimeSpan.FromSeconds(10);

    private const int DefaultHttpPort = 80;

    private const int DefaultHttpsPort = 443;

    private readonly IOriginConnector? connector;

    private readonly IOriginTlsConnector? tlsConnector;

    private readonly bool verifyCertificate;

    /// <summary>Makes an endpoint.</summary>
    /// <param name="relayPath">The absolute path, without a query or fragment and without a <c>..</c> segment, that is the relay resource.</param>
    /// <param name="gatewayHost">The gateway's host name or address, an IPv6 literal without brackets.</param>
    /// <param name="gatewayPort">The gateway's port, 1 to 65535.</param>
    /// <param name="gatewayPath">The absolute path, as <paramref name="relayPath"/> is, that is the gateway resource.</param>
    /// <param name="connector">Opens the connection to the gateway; it alone decides which addresses may be reached.</param>
    /// <param name="gatewayTimeout">How long opening the connection and then waiting for the gateway's answer may each take; <see cref="DefaultGatewayTimeout"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A text or the connector is null.</exception>
    /// <exception cref="ArgumentException">A path is not a plain absolute path or the host is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The port is out of range or the timeout is not positive.</exception>
    public ObliviousRelayEndpoint(string relayPath, string gatewayHost, int gatewayPort, string gatewayPath, IOriginConnector connector, TimeSpan? gatewayTimeout = null)
        : this(relayPath, gatewayHost, gatewayPort, gatewayPath, connector, null, true, gatewayTimeout)
    {
        ArgumentNullException.ThrowIfNull(connector);
    }

    /// <summary>
    /// Makes an endpoint whose gateway is an <c>https</c> URL (ADR-0215 amendment 2; RFC 9458 section 6.2): the connection is opened through the
    /// outbound TLS seam, which verifies the gateway's certificate against its host name unless told not to. The server constructs no transport.
    /// </summary>
    /// <param name="relayPath">The absolute path, without a query or fragment and without a <c>..</c> segment, that is the relay resource.</param>
    /// <param name="gatewayHost">The gateway's host name or address, an IPv6 literal without brackets; it is also the server name the certificate must carry.</param>
    /// <param name="gatewayPort">The gateway's port, 1 to 65535.</param>
    /// <param name="gatewayPath">The absolute path, as <paramref name="relayPath"/> is, that is the gateway resource.</param>
    /// <param name="tlsConnector">Opens the TLS connection to the gateway; it alone decides which addresses may be reached.</param>
    /// <param name="verifyCertificate"><see langword="true"/> (the default) refuses a gateway certificate that does not chain to a trusted root or name the host; <see langword="false"/> accepts any, and only an explicit option may ask for it.</param>
    /// <param name="gatewayTimeout">How long opening the connection and then waiting for the gateway's answer may each take; <see cref="DefaultGatewayTimeout"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A text or the connector is null.</exception>
    /// <exception cref="ArgumentException">A path is not a plain absolute path or the host is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The port is out of range or the timeout is not positive.</exception>
    public ObliviousRelayEndpoint(string relayPath, string gatewayHost, int gatewayPort, string gatewayPath, IOriginTlsConnector tlsConnector, bool verifyCertificate = true, TimeSpan? gatewayTimeout = null)
        : this(relayPath, gatewayHost, gatewayPort, gatewayPath, null, tlsConnector, verifyCertificate, gatewayTimeout)
    {
        ArgumentNullException.ThrowIfNull(tlsConnector);
    }

    private ObliviousRelayEndpoint(string relayPath, string gatewayHost, int gatewayPort, string gatewayPath, IOriginConnector? connector, IOriginTlsConnector? tlsConnector, bool verifyCertificate, TimeSpan? gatewayTimeout)
    {
        ArgumentNullException.ThrowIfNull(relayPath);
        ArgumentException.ThrowIfNullOrEmpty(gatewayHost);
        ArgumentNullException.ThrowIfNull(gatewayPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(gatewayPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(gatewayPort, ushort.MaxValue);
        if (!ObliviousGatewayEndpoint.IsPlainAbsolutePath(relayPath) || !ObliviousGatewayEndpoint.IsPlainAbsolutePath(gatewayPath))
        {
            throw new ArgumentException("A relay path and a gateway path must each be an absolute path with no query, fragment or '..' segment.", nameof(relayPath));
        }

        var timeout = gatewayTimeout ?? DefaultGatewayTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        RelayPath = relayPath;
        GatewayHost = gatewayHost;
        GatewayPort = gatewayPort;
        GatewayPath = gatewayPath;
        this.connector = connector;
        this.tlsConnector = tlsConnector;
        this.verifyCertificate = verifyCertificate;
        GatewayTimeout = timeout;
    }

    /// <summary>The configured relay path.</summary>
    public string RelayPath { get; }

    /// <summary>The gateway's host name or address.</summary>
    public string GatewayHost { get; }

    /// <summary>The gateway's port.</summary>
    public int GatewayPort { get; }

    /// <summary>The gateway's path, the target of the forwarded <c>POST</c>.</summary>
    public string GatewayPath { get; }

    /// <summary>How long opening the connection to the gateway, and then waiting for its answer, may each take.</summary>
    public TimeSpan GatewayTimeout { get; }

    /// <summary>Whether the gateway URL is <c>https</c>: the connection is TLS and the certificate is checked unless the endpoint was told not to.</summary>
    public bool IsGatewaySecure => tlsConnector is not null;

    // Opens the connection to the gateway: through the TLS seam (server name the gateway host) for an https gateway, else the plain one.
    internal ValueTask<IConnection> ConnectAsync(CancellationToken cancellationToken) =>
        tlsConnector is null
            ? connector!.ConnectAsync(GatewayHost, GatewayPort, GatewayTimeout, cancellationToken)
            : tlsConnector.ConnectAsync(GatewayHost, GatewayPort, GatewayHost, verifyCertificate, GatewayTimeout, cancellationToken);

    // The gateway's own Host field value: the port is left out only when it is the one the URL's scheme implies; an IPv6 literal is bracketed.
    internal string GatewayHostField =>
        (GatewayHost.Contains(':') ? $"[{GatewayHost}]" : GatewayHost) + (GatewayPort == (IsGatewaySecure ? DefaultHttpsPort : DefaultHttpPort) ? string.Empty : $":{GatewayPort}");

    internal bool ClaimsPath(string path) => path == RelayPath;
}
