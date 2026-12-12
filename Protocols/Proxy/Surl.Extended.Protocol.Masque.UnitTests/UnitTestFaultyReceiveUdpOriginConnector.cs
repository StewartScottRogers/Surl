using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>An <see cref="IUdpOriginConnector"/> whose flows fail on the first receive, as a socket does on an ICMP error, so a test shows one failed flow closes alone.</summary>
internal sealed class UnitTestFaultyReceiveUdpOriginConnector : IUdpOriginConnector
{
    private int opened;

    /// <summary>How many flows were opened.</summary>
    public int Opened => Volatile.Read(ref opened);

    public ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref opened);
        return ValueTask.FromResult<IUdpOriginFlow>(new FaultyFlow());
    }

    private sealed class FaultyFlow : IUdpOriginFlow
    {
        public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The receive failed.");

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
