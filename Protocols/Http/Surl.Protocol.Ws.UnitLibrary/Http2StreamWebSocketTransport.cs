using Surl.Http2;

namespace Surl.Protocol.Ws;

/// <summary>
/// The <c>DATA</c> of an HTTP/2 extended <c>CONNECT</c> stream as a <see cref="IWebSocketTransport"/> (RFC 8441
/// section 5): the client's <c>DATA</c> is what is read, the server's <c>DATA</c> what is written, and the
/// server's half ends with <c>END_STREAM</c>. There is no lingering close: the stream is its own.
/// </summary>
internal sealed class Http2StreamWebSocketTransport(Http2RequestStream stream) : IWebSocketTransport
{
    // The rest of the DATA piece last read that the caller's buffer could not hold.
    private ReadOnlyMemory<byte> unread = ReadOnlyMemory<byte>.Empty;

    /// <summary>Whether the server's half ended with <c>END_STREAM</c>.</summary>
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
    public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Every write of the session runs on a token the exchange's cancellation cancels, so a write whose
        // token is not cancelled while the exchange is, is the farewell of a limit (ADR-0116 amendment 1):
        // one DATA frame ending the stream, on a deadline of its own, since the stream cuts every other write off.
        if (stream.IsExchangeCancelled)
        {
            await WriteFarewellAsync(bytes, cancellationToken);

            return;
        }

        // The stream's write takes no token; a write given up on ends here, so nothing that waits for it is held.
        await stream.WriteDataAsync(bytes, endStream: false).WaitAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // A client that reset the stream, or closed the connection, has nothing to read an END_STREAM;
        // the farewell has already ended the stream.
        if (stream.HasRequestBodyEndedEarly || HasEndedServerHalf)
        {
            return;
        }

        HasEndedServerHalf = true;
        await stream.WriteDataAsync(ReadOnlyMemory<byte>.Empty, endStream: true);
    }

    /// <inheritdoc/>
    public Task LingerAsync(CancellationToken endingToken) => Task.CompletedTask;

    private async Task WriteFarewellAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        if (stream.HasRequestBodyEndedEarly)
        {
            return;
        }

        if (await stream.TryWriteFarewellDataAsync(bytes))
        {
            HasEndedServerHalf = true;

            return;
        }

        // The windows cannot hold the frame and nothing was written: the stream is reset instead.
        await stream.WriteFarewellResetAsync(Http2ErrorCode.Cancel);
        throw new OperationCanceledException(cancellationToken);
    }
}
