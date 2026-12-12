namespace Surl.Protocol.Abstractions;

/// <summary>
/// Opens a protocol server's outbound TLS connection to an origin, named by host name or address and
/// port, without the server constructing a socket or an <c>SslStream</c> (ADR-0222, decision 4). The
/// Oblivious DoH proxy's <c>https</c> hop and the OHTTP relay's <c>https</c> gateway use it. Only
/// <c>Surl.Networking</c> implements it over sockets, and it alone decides which addresses may be
/// reached, by the same <see cref="AllowedOriginRule"/> as <see cref="IOriginConnector"/>; server tests
/// use <see cref="InMemoryOriginTlsConnector"/>.
/// </summary>
public interface IOriginTlsConnector
{
    /// <summary>
    /// Connects to <paramref name="host"/> on <paramref name="port"/> and runs a TLS client handshake
    /// offering the ALPN protocol <c>http/1.1</c>.
    /// </summary>
    /// <param name="host">A DNS name, an IPv4 literal, or an IPv6 literal without brackets.</param>
    /// <param name="port">The origin's port, 1 to 65535.</param>
    /// <param name="serverName">The name sent as SNI and the certificate must carry when verifying.</param>
    /// <param name="verifyCertificate">
    /// <see langword="true"/> to refuse a certificate that does not chain to a trusted root or does not
    /// name <paramref name="serverName"/>; <see langword="false"/> to accept any certificate.
    /// </param>
    /// <param name="timeout">How long resolving, connecting and the handshake may take together.</param>
    /// <param name="cancellationToken">The exchange's cancellation token.</param>
    /// <returns>The open, TLS-wrapped connection to the origin.</returns>
    /// <exception cref="OriginConnectionException">
    /// <see cref="OriginConnectionFailure.HostNotFound"/>, <see cref="OriginConnectionFailure.NotAllowed"/>,
    /// <see cref="OriginConnectionFailure.Refused"/>, <see cref="OriginConnectionFailure.Unreachable"/>,
    /// <see cref="OriginConnectionFailure.TimedOut"/> or <see cref="OriginConnectionFailure.TlsHandshakeFailed"/>.
    /// </exception>
    ValueTask<IConnection> ConnectAsync(
        string host, int port, string serverName, bool verifyCertificate, TimeSpan timeout, CancellationToken cancellationToken);
}
