namespace Surl.Protocol.Abstractions;

/// <summary>
/// Opens a protocol server's outbound UDP flow to an origin, named by host name or address and
/// port, without the server constructing a socket (ADR-0216, decision 4). The MASQUE proxy's
/// CONNECT-UDP and CONNECT-IP use it. Only <c>Surl.Networking</c> implements it over sockets, and
/// it alone decides which addresses may be reached; server tests use
/// <see cref="InMemoryUdpOriginConnector"/>.
/// </summary>
public interface IUdpOriginConnector
{
    /// <summary>
    /// Opens a flow that sends to <paramref name="host"/> on <paramref name="port"/> and delivers
    /// only datagrams from that destination.
    /// </summary>
    /// <param name="host">A DNS name, an IPv4 literal, or an IPv6 literal without brackets.</param>
    /// <param name="port">The origin's port, 1 to 65535.</param>
    /// <param name="timeout">How long resolving the name and opening the flow may take together.</param>
    /// <param name="cancellationToken">The exchange's cancellation token.</param>
    /// <returns>The open flow to the origin.</returns>
    /// <exception cref="OriginConnectionException">
    /// <see cref="OriginConnectionFailure.HostNotFound"/>, <see cref="OriginConnectionFailure.NotAllowed"/>,
    /// <see cref="OriginConnectionFailure.Unreachable"/> or <see cref="OriginConnectionFailure.TimedOut"/>.
    /// <see cref="OriginConnectionFailure.Refused"/> is never used for UDP.
    /// </exception>
    ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);
}
