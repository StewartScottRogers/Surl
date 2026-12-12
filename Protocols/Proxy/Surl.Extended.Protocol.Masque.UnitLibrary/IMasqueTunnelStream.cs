using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// What a <see cref="MasqueUdpTunnel"/> needs of the extended <c>CONNECT</c> session it relays for: the capsules and HTTP
/// Datagrams of the client, and a way to send one back. <see cref="Http3MasqueTunnelStream"/> is the real one; tests of the
/// tunnel's own rules use a hand-written one.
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
