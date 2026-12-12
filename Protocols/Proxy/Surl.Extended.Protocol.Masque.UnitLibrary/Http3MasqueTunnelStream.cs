using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>An <see cref="IMasqueTunnelStream"/> over one <see cref="Http3ExtendedConnectSession"/>.</summary>
/// <param name="session">The session.</param>
internal sealed class Http3MasqueTunnelStream(Http3ExtendedConnectSession session) : IMasqueTunnelStream
{
    /// <inheritdoc />
    public Task<Http3Capsule?> ReadCapsuleAsync(CancellationToken cancellationToken) => session.ReadCapsuleAsync(cancellationToken);

    /// <inheritdoc />
    public Task WriteCapsuleAsync(Http3Capsule capsule, CancellationToken cancellationToken) => session.WriteCapsuleAsync(capsule, cancellationToken);

    /// <inheritdoc />
    public ValueTask<byte[]?> ReceiveDatagramAsync(CancellationToken cancellationToken) => session.ReceiveDatagramAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask<bool> SendHttpDatagramAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        session.SendHttpDatagramAsync(payload, cancellationToken);
}
