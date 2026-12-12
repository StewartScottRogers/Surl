using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IUdpOriginConnector"/> over an <see cref="InMemoryUdpOriginConnector"/> whose flows finish disposing after a
/// yield, as a socket flow does, so a server is also tested when disposal does not complete at once.
/// </summary>
/// <param name="inner">The connector that records and scripts.</param>
internal sealed class UnitTestYieldingUdpOriginConnector(InMemoryUdpOriginConnector inner) : IUdpOriginConnector
{
    public async ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return new YieldingFlow(await inner.ConnectAsync(host, port, timeout, cancellationToken));
    }

    private sealed class YieldingFlow(IUdpOriginFlow flow) : IUdpOriginFlow
    {
        public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) => flow.SendAsync(datagram, cancellationToken);

        public ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken) => flow.ReceiveAsync(buffer, cancellationToken);

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            await flow.DisposeAsync();
        }
    }
}
