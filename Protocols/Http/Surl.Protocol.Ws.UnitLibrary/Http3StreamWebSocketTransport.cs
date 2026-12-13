using Surl.Http3;

namespace Surl.Protocol.Ws;

/// <summary>
/// The <c>DATA</c> of an HTTP/3 extended <c>CONNECT</c> request stream as a <see cref="IWebSocketTransport"/> (RFC 9220
/// section 3): the client's <c>DATA</c> is what is read, the server's <c>DATA</c> what is written, and the server's half
/// ends with the stream's <c>FIN</c>. There is no lingering close: the stream is its own.
/// </summary>
internal sealed class Http3StreamWebSocketTransport(Http3RequestStream stream) : IWebSocketTransport
{
    // The rest of the DATA piece last read that the caller's buffer could not hold.
    private ReadOnlyMemory<byte> unread = ReadOnlyMemory<byte>.Empty;

    /// <summary>Whether the server's half ended with <c>FIN</c>.</summary>
    public bool HasEndedServerHalf { get; private set; }

    /// <inheritdoc/>
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (unread.IsEmpty)
        {
            if (await stream.ReadBodyAsync(cancellationToken) is not { } piece)
            {
                return 0;
            }

            unread = piece;
        }

        var count = Math.Min(unread.Length, buffer.Length);
        unread[..count].CopyTo(buffer);
        unread = unread[count..];

        return count;
    }

    /// <inheritdoc/>
    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        await stream.WriteDataAsync(bytes, endStream: false, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // A client that reset the stream, or closed the connection, has nothing to read a FIN.
        if (stream.HasRequestBodyEndedEarly)
        {
            return;
        }

        HasEndedServerHalf = true;
        await stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true, cancellationToken);
    }

    /// <inheritdoc/>
    public Task LingerAsync(CancellationToken endingToken) => Task.CompletedTask;
}
