using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// An HTTP/1.1 connection after the <c>101</c> as a <see cref="IWebSocketTransport"/>: reads go through the
/// reader that read the upgrade request, so bytes it already buffered come first, and the half-close is followed
/// by the lingering close of ADR-0071 decision 5.
/// </summary>
internal sealed class ConnectionWebSocketTransport(IConnection connection, HttpConnectionReader reader, WebSocketLingeringClose lingeringClose) : IWebSocketTransport
{
    /// <inheritdoc/>
    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => reader.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<bool> WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await connection.WriteAsync(bytes, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => connection.CompleteWritesAsync(cancellationToken);

    /// <inheritdoc/>
    public Task LingerAsync(CancellationToken endingToken) => lingeringClose.LingerAsync(endingToken);
}
