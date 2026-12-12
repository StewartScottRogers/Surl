using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The two steps a TCP and a UDP origin connector share: resolving a host, and keeping only the
/// addresses an <see cref="AllowedOriginRule"/> admits. Resolving comes before checking, so a name
/// that resolves to a forbidden address cannot get past the rule.
/// </summary>
internal static class OriginResolution
{
    /// <summary>
    /// Resolves <paramref name="host"/> and fails with <see cref="OriginConnectionFailure.HostNotFound"/>
    /// when the name does not resolve or has no address.
    /// </summary>
    /// <param name="resolve">The resolver.</param>
    /// <param name="host">The name or IP literal.</param>
    /// <param name="cancellationToken">Cuts the resolution off.</param>
    /// <returns>The addresses, in the resolver's order; never empty.</returns>
    internal static async Task<IPAddress[]> ResolveAsync(
        Func<string, CancellationToken, Task<IPAddress[]>> resolve, string host, CancellationToken cancellationToken)
    {
        try
        {
            var addresses = await resolve(host, cancellationToken);

            return addresses.Length > 0
                ? addresses
                : throw HostNotFound(host, "it has no addresses");
        }
        catch (SocketException exception)
        {
            throw HostNotFound(host, "the name could not be resolved", exception);
        }
    }

    /// <summary>
    /// Keeps the end points on <paramref name="port"/> that <paramref name="rule"/> admits, in order and without repeats.
    /// </summary>
    /// <param name="rule">Which origins may be reached.</param>
    /// <param name="host">The host as named, for the message.</param>
    /// <param name="port">The origin's port.</param>
    /// <param name="addresses">What the host resolved to.</param>
    /// <returns>The admitted end points; never empty.</returns>
    /// <exception cref="OriginConnectionException"><see cref="OriginConnectionFailure.NotAllowed"/>: the rule admits none.</exception>
    internal static IPEndPoint[] AdmittedEndPoints(AllowedOriginRule rule, string host, int port, IPAddress[] addresses)
    {
        var admitted = addresses
            .Select(address => new IPEndPoint(DataConnectionPeer.Normalize(address), port))
            .Distinct()
            .Where(rule.Admits)
            .ToArray();

        return admitted.Length > 0
            ? admitted
            : throw new OriginConnectionException(
                OriginConnectionFailure.NotAllowed,
                $"Origin {host}:{port} is not an allowed origin: the rule admits none of {string.Join(", ", addresses.Select(address => address.ToString()))}.");
    }

    private static OriginConnectionException HostNotFound(string host, string reason, Exception? cause = null) =>
        new(OriginConnectionFailure.HostNotFound, $"Origin {host} did not resolve: {reason}.", cause);
}
