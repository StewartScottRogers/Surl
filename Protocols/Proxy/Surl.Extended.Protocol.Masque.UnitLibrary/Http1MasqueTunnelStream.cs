using Surl.Http3;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IMasqueTunnelStream"/> over an HTTP/1.1 connection that has switched protocols (RFC 9298 section 3.3, RFC 9297
/// section 3.2): the connection's bytes are the Capsule Protocol, and every HTTP Datagram travels as a <c>DATAGRAM</c> capsule
/// (RFC 9297 section 3.5), because TCP has no datagram frames.
/// </summary>
/// <remarks>
/// The bytes the reader buffered past the request head are the first capsule bytes. A capsule longer than
/// <see cref="MaxCapsuleValueLength"/> or cut off by the end of the connection ends the capsules, the first by an
/// <see cref="InvalidDataException"/> the tunnel notes. Writes are one at a time, so capsules never interleave.
/// </remarks>
/// <param name="connection">The connection, written to.</param>
/// <param name="reader">The reader the request head was read with; it holds any bytes read past the head.</param>
internal sealed class Http1MasqueTunnelStream(IConnection connection, HttpConnectionReader reader) : IMasqueTunnelStream
{
    /// <summary>The longest Capsule Value read: an IP packet of 65535 bytes, its context ID and room to spare.</summary>
    public const int MaxCapsuleValueLength = 1 << 17;

    private const int ReadChunkLength = 4096;

    private readonly SemaphoreSlim writeGate = new(1, 1);
    private byte[] pending = [];

    /// <inheritdoc />
    public async Task<Http3Capsule?> ReadCapsuleAsync(CancellationToken cancellationToken)
    {
        var chunk = new byte[ReadChunkLength];
        while (true)
        {
            if (TakeCapsule() is { } capsule)
            {
                return capsule;
            }

            var read = await reader.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                return null;
            }

            pending = [.. pending, .. chunk.AsSpan(0, read)];
        }
    }

    /// <inheritdoc />
    public async Task WriteCapsuleAsync(Http3Capsule capsule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        byte[] bytes = [.. QuicVariableLengthInteger.Encode(capsule.Type), .. QuicVariableLengthInteger.Encode((ulong)capsule.Value.Length), .. capsule.Value];
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await connection.WriteAsync(bytes, cancellationToken);
        }
        finally
        {
            writeGate.Release();
        }
    }

    /// <summary>Waits until the tunnel ends: this stream carries no HTTP Datagram but as a capsule, and the capsules are read by <see cref="ReadCapsuleAsync"/>.</summary>
    /// <param name="cancellationToken">Cancelled when the tunnel ends.</param>
    /// <returns>Always <see langword="null"/>, once cancelled.</returns>
    public ValueTask<byte[]?> ReceiveDatagramAsync(CancellationToken cancellationToken) =>
        new(Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(_ => (byte[]?)null, TaskScheduler.Default));

    /// <inheritdoc />
    public async ValueTask<bool> SendHttpDatagramAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        await WriteCapsuleAsync(new Http3Capsule(Http3Capsule.DatagramType, payload.ToArray()), cancellationToken);
        return true;
    }

    // The first whole capsule of the bytes read so far, or null while more are needed.
    private Http3Capsule? TakeCapsule()
    {
        if (!QuicVariableLengthInteger.TryRead(pending, out var type, out var typeLength)
            || !QuicVariableLengthInteger.TryRead(pending.AsSpan(typeLength), out var length, out var lengthLength))
        {
            return null;
        }

        if (length > MaxCapsuleValueLength)
        {
            throw new InvalidDataException($"A capsule of {length} bytes is past the {MaxCapsuleValueLength}-byte limit.");
        }

        var headerLength = typeLength + lengthLength;
        var end = headerLength + (int)length;
        if (pending.Length < end)
        {
            return null;
        }

        var capsule = new Http3Capsule(type, pending[headerLength..end]);
        pending = pending[end..];
        return capsule;
    }
}
