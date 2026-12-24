using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Wraps the connection a protocol server is handed and reports every byte it reads or
/// writes to the exchange log, so a server cannot forget to log one (ADR-0004, section 5). It also
/// notes why a half-close failed, which the server reading the failure's message is not told
/// (ADR-0207, Amendment 6).
/// </summary>
/// <param name="connection">The accepted connection.</param>
/// <param name="log">The exchange's log.</param>
internal sealed class RecordingConnection(IConnection connection, IExchangeLog log) : IConnection
{
    /// <inheritdoc/>
    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    /// <inheritdoc/>
    public EndPoint RemoteEndPoint => connection.RemoteEndPoint;

    /// <summary>
    /// Reads from the connection and reports the bytes read, if any, as received.
    /// </summary>
    /// <param name="buffer">Where the bytes go.</param>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>How many bytes were read; 0 once the peer has half-closed.</returns>
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var count = await connection.ReadAsync(buffer, cancellationToken);

        if (count > 0)
        {
            log.BytesReceived(buffer.Span[..count]);
        }

        return count;
    }

    /// <summary>
    /// Peeks at the client's next byte on the wrapped connection without reporting it: the
    /// byte is not consumed, so the read that later takes it reports it as received, once.
    /// </summary>
    /// <param name="wait">The longest to wait; <see cref="TimeSpan.Zero"/> only looks at what has already arrived.</param>
    /// <param name="cancellationToken">Cuts the wait off.</param>
    /// <returns>The next byte, or <see langword="null"/> when none arrived within <paramref name="wait"/>.</returns>
    public ValueTask<byte?> PeekByteAsync(TimeSpan wait, CancellationToken cancellationToken) =>
        connection.PeekByteAsync(wait, cancellationToken);

    /// <inheritdoc/>
    public ValueTask<PeerWatchOutcome> WatchForPeerCloseAsync(int maxBufferedBytes, CancellationToken cancellationToken) =>
        connection.WatchForPeerCloseAsync(maxBufferedBytes, cancellationToken);

    /// <summary>
    /// Reports the bytes as sent, then writes them to the connection: a peer can read them the moment
    /// they reach the transport, so a test that has seen them must find them in the event stream already.
    /// The report comes before the write, so a write that throws or is cancelled has already been
    /// recorded as sent: a recorded send is not proof that the peer received the bytes.
    /// </summary>
    /// <param name="bytes">The bytes to send.</param>
    /// <param name="cancellationToken">Cuts the write off.</param>
    /// <returns>
    /// A task that completes once every byte has been handed to the transport, or faults with the
    /// wrapped write's failure after the bytes were recorded as sent.
    /// </returns>
    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        log.BytesSent(bytes.Span);

        return connection.WriteAsync(bytes, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await connection.CompleteWritesAsync(cancellationToken);
        }
        catch (Exception failure) when (failure is IOException { InnerException: SocketException })
        {
            log.Note(LoggedFailure.Describe(failure));
            throw;
        }
    }

    /// <inheritdoc/>
    public void Abort() => connection.Abort();

    /// <inheritdoc/>
    public TlsSession? TlsSession => connection.TlsSession;

    /// <summary>
    /// Upgrades the wrapped connection, so reads and writes after it still pass through here
    /// and the exchange log goes on recording plaintext (ADR-0010, section 1).
    /// </summary>
    /// <param name="cancellationToken">Cuts the handshake off.</param>
    /// <returns>The negotiated session.</returns>
    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        connection.UpgradeToTlsAsync(cancellationToken);

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
