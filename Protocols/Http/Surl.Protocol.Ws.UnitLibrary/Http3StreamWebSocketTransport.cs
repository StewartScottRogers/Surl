using Surl.Http3;

namespace Surl.Protocol.Ws;

/// <summary>
/// The <c>DATA</c> of an HTTP/3 extended <c>CONNECT</c> request stream as a <see cref="IWebSocketTransport"/> (RFC 9220
/// section 3): the client's <c>DATA</c> is what is read, the server's <c>DATA</c> what is written, and the server's half
/// ends with the stream's <c>FIN</c>. There is no lingering close: the stream is its own. Once the client's
/// <c>STOP_SENDING</c> ended the server's half a write answers <see langword="false"/> (RFC 9000 section 3.5).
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
    public ValueTask<bool> WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        TryWriteDataAsync(bytes, endStream: false, cancellationToken);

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
        await TryWriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true, cancellationToken);
    }

    /// <inheritdoc/>
    public Task LingerAsync(CancellationToken endingToken) => Task.CompletedTask;

    // False when the client's STOP_SENDING ended the server's half: the write refuses it under the connection's lock.
    private async ValueTask<bool> TryWriteDataAsync(ReadOnlyMemory<byte> bytes, bool endStream, CancellationToken cancellationToken)
    {
        try
        {
            await stream.WriteDataAsync(bytes, endStream, cancellationToken);

            return true;
        }
        catch (InvalidOperationException) when (stream.HasClientStoppedAnswer)
        {
            return false;
        }
    }
}
