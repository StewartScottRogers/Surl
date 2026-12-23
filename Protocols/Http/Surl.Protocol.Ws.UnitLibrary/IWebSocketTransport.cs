namespace Surl.Protocol.Ws;

/// <summary>
/// The duplex byte stream one WebSocket session runs over (ADR-0227 decision 1): an HTTP/1.1 connection after
/// the <c>101</c>, or the <c>DATA</c> of an HTTP/2 extended <c>CONNECT</c> stream. <see cref="WebSocketExchange"/>
/// is written once over it, so echo, served entries and subprotocols behave the same over each.
/// </summary>
internal interface IWebSocketTransport
{
    /// <summary>Reads at least one byte, or returns 0 once the client ended its half.</summary>
    /// <param name="buffer">Where the bytes go.</param>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The bytes read; 0 when the client ended its half or reset.</returns>
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);

    /// <summary>Writes <paramref name="bytes"/> to the client, unless the client closed the stream they would go on.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="cancellationToken">Cuts the write off.</param>
    /// <returns>
    /// <see langword="true"/> once the bytes are written; <see langword="false"/> when the stream takes no more of them - an
    /// HTTP/2 <c>RST_STREAM</c>, an HTTP/3 <c>STOP_SENDING</c>, or a client gone before a farewell - and not all were written.
    /// </returns>
    ValueTask<bool> WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    /// <summary>Ends the server's half: a TCP half-close, or <c>END_STREAM</c>.</summary>
    /// <param name="cancellationToken">Cuts the write off.</param>
    /// <returns>A task that completes when the half is ended.</returns>
    ValueTask CompleteWritesAsync(CancellationToken cancellationToken);

    /// <summary>Reads and discards what the client still sends after the server's half ended, as long as its transport needs it.</summary>
    /// <param name="endingToken">What ends the wait at once.</param>
    /// <returns>A task that completes when the linger has ended.</returns>
    Task LingerAsync(CancellationToken endingToken);
}
