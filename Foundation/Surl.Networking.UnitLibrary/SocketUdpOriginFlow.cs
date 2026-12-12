using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// An <see cref="IUdpOriginFlow"/> over one connected UDP socket, which the operating system limits to
/// datagrams from the destination (ADR-0216, decision 4).
/// </summary>
/// <remarks>
/// An ICMP error the system reports on a receive (<see cref="SocketError.ConnectionReset"/> on Windows,
/// <see cref="SocketError.ConnectionRefused"/> elsewhere) is skipped: UDP has no connection to refuse. A
/// datagram longer than the buffer is cut to it on every platform.
/// </remarks>
internal sealed class SocketUdpOriginFlow(Socket socket) : IUdpOriginFlow
{
    private int disposed;

    /// <summary>
    /// The local end point the flow sends from.
    /// </summary>
    internal System.Net.EndPoint LocalEndPoint => socket.LocalEndPoint!;

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException">The datagram is longer than 65507 bytes.</exception>
    public async ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(datagram.Length, InMemoryUdpOriginFlow.MaximumDatagramLength);

        await socket.SendAsync(datagram, SocketFlags.None, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        while (Volatile.Read(ref disposed) == 0)
        {
            try
            {
                return await socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken);
            }
            catch (SocketException exception) when (exception.SocketErrorCode == SocketError.MessageSize)
            {
                return buffer.Length;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
            {
                // An ICMP error for an earlier send: not a datagram, so wait for the next one.
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException && Volatile.Read(ref disposed) != 0)
            {
                return -1;
            }
        }

        return -1;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            socket.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
