using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IUdpOriginConnector"/> whose flow throws when a datagram is sent to it, as a socket would on a failed send,
/// and records its disposal, so a test shows the proxy closes the flow and reports the tunnel closed when a relay fails.
/// </summary>
/// <param name="finishesDisposingLater">Whether disposal completes after a yield, not at once.</param>
internal sealed class UnitTestThrowingUdpOriginConnector(bool finishesDisposingLater) : IUdpOriginConnector
{
    private readonly ThrowingFlow flow = new(finishesDisposingLater);

    /// <summary>Whether the flow was disposed.</summary>
    public bool Disposed => flow.Disposed;

    public ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IUdpOriginFlow>(flow);

    private sealed class ThrowingFlow(bool finishesDisposingLater) : IUdpOriginFlow
    {
        private readonly TaskCompletionSource never = new();
        private volatile bool disposed;

        public bool Disposed => disposed;

        public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The send failed.");

        public async ValueTask<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            await never.Task.WaitAsync(cancellationToken);
            return -1;
        }

        public async ValueTask DisposeAsync()
        {
            if (finishesDisposingLater)
            {
                await Task.Yield();
            }

            disposed = true;
        }
    }
}
