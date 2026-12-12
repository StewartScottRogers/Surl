using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The step a plain and a TLS origin connector share: connecting a TCP transport to the first of the admitted
/// end points that accepts, and reporting the last failure when none does.
/// </summary>
internal static class OriginTransportConnection
{
    /// <summary>
    /// Connects to <paramref name="targets"/> in order until one accepts.
    /// </summary>
    /// <param name="sockets">Makes the connect.</param>
    /// <param name="host">The host as named, for the messages.</param>
    /// <param name="targets">The admitted end points; never empty.</param>
    /// <param name="cancellationToken">Cuts the connect off.</param>
    /// <returns>The first connected transport.</returns>
    /// <exception cref="OriginConnectionException">
    /// Every target failed: <see cref="OriginConnectionFailure.Refused"/> for a refused connect on the last,
    /// <see cref="OriginConnectionFailure.Unreachable"/> for any other socket error.
    /// </exception>
    internal static async Task<DataTransport> ConnectFirstAsync(
        IOriginSockets sockets, string host, IPEndPoint[] targets, CancellationToken cancellationToken)
    {
        OriginConnectionException? lastFailure = null;

        foreach (var target in targets)
        {
            try
            {
                return await sockets.ConnectAsync(target, cancellationToken);
            }
            catch (SocketException exception)
            {
                lastFailure = new OriginConnectionException(
                    exception.SocketErrorCode == SocketError.ConnectionRefused ? OriginConnectionFailure.Refused : OriginConnectionFailure.Unreachable,
                    $"Origin {host} could not be reached at {target}.",
                    exception);
            }
        }

        throw lastFailure!;
    }
}
