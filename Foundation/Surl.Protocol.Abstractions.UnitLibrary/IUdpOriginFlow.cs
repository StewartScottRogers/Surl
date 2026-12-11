namespace Surl.Protocol.Abstractions;

/// <summary>
/// A connected outbound UDP flow: it sends to one destination and delivers datagrams from that
/// destination only (ADR-0216, decision 4). Disposing it closes the flow.
/// </summary>
public interface IUdpOriginFlow : IAsyncDisposable
{
    /// <summary>
    /// Sends one datagram to the destination.
    /// </summary>
    /// <param name="datagram">The whole datagram payload; at most 65507 bytes.</param>
    /// <param name="cancellationToken">Cuts the send off.</param>
    /// <returns>A task that ends once the datagram is handed to the transport.</returns>
    /// <exception cref="ObjectDisposedException">The flow is disposed.</exception>
    ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken);

    /// <summary>
    /// Waits for the next datagram from the destination and copies it into <paramref name="buffer"/>;
    /// a datagram longer than the buffer is cut to it, as a UDP receive does.
    /// </summary>
    /// <param name="buffer">Where the datagram is copied.</param>
    /// <param name="cancellationToken">Ends the wait with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The datagram's length in the buffer, 0 for an empty datagram, or -1 once the flow is disposed.</returns>
    ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken);
}
