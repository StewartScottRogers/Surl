using System.Net.Security;
using Surl.Tls13Stream;
using Surl.TlsSrp;

namespace Surl.Networking;

/// <summary>Sends the TLS close_notify alert on whichever secured stream a server handshake returned (ADR-0122 decision 5, ADR-0157).</summary>
internal static class TlsCloseNotify
{
    /// <summary>Sends close_notify on <paramref name="securedStream"/>; a stream of no known kind, or none, has none to send.</summary>
    /// <param name="securedStream">The stream the handshake returned, or <see langword="null"/> for an unsecured connection.</param>
    /// <param name="cancellationToken">Cuts the send off.</param>
    /// <returns>A task that completes once the alert is written.</returns>
    internal static Task SendAsync(Stream? securedStream, CancellationToken cancellationToken) => securedStream switch
    {
        UncancelledReadStream uncancelled => SendAsync(uncancelled.Inner, cancellationToken),
        SslStream sslStream => sslStream.ShutdownAsync(),
        TlsSrpStream tlsSrpStream => tlsSrpStream.ShutdownAsync(cancellationToken),
        Tls13ServerStream tls13Stream => tls13Stream.ShutdownAsync(cancellationToken),
        _ => Task.CompletedTask,
    };
}
