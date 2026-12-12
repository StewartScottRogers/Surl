using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IUdpOriginConnector"/> that holds each request until a test calls <see cref="Release"/>, so a test can change
/// what the client has done while the proxy is still deciding.
/// </summary>
/// <param name="inner">The connector that records and scripts.</param>
internal sealed class UnitTestGatedUdpOriginConnector(InMemoryUdpOriginConnector inner) : IUdpOriginConnector
{
    private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool isWaiting;

    /// <summary>Whether a request is being held.</summary>
    public bool IsWaiting => isWaiting;

    /// <summary>Lets every held and later request through.</summary>
    public void Release() => gate.TrySetResult();

    public async ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        isWaiting = true;
        await gate.Task.WaitAsync(cancellationToken);
        return await inner.ConnectAsync(host, port, timeout, cancellationToken);
    }
}
