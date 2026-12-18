using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// What a <see cref="MasqueUdpTunnel"/> or <see cref="MasqueIpTunnel"/> needs of the exchange it relays for: the capsules and
/// HTTP Datagrams of the client, and a way to send one back. There are two real ones, <see cref="Http3MasqueTunnelStream"/>
/// over an HTTP/3 extended <c>CONNECT</c> session and <see cref="Http1MasqueTunnelStream"/> over an upgraded HTTP/1.1
/// connection; tests of the tunnels' own rules use a hand-written one.
/// </summary>
internal interface IMasqueTunnelStream
{
    /// <summary>Reads the next capsule of the request stream.</summary>
    /// <param name="cancellationToken">Cuts the read off.</param>
    /// <returns>The capsule, or <see langword="null"/> once the stream has ended or been reset.</returns>
    Task<Http3Capsule?> ReadCapsuleAsync(CancellationToken cancellationToken);

    /// <summary>Writes one capsule on the request stream.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <param name="cancellationToken">Cuts the write off.</param>
    /// <returns>A task that completes when the capsule is written.</returns>
    Task WriteCapsuleAsync(Http3Capsule capsule, CancellationToken cancellationToken);

    /// <summary>Waits for the payload of the next HTTP Datagram of the session.</summary>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The payload, context ID first, or <see langword="null"/> once the session has ended and none is left.</returns>
    ValueTask<byte[]?> ReceiveDatagramAsync(CancellationToken cancellationToken);

    /// <summary>Sends an HTTP Datagram payload, context ID first, as a QUIC <c>DATAGRAM</c> or a <c>DATAGRAM</c> capsule.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="cancellationToken">Cuts the send off.</param>
    /// <returns><see langword="true"/> when it was sent, <see langword="false"/> when it fitted neither and was dropped.</returns>
    ValueTask<bool> SendHttpDatagramAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken);
}
