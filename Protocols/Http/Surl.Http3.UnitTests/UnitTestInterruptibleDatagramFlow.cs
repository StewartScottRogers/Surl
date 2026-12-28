using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http3;

/// <summary>
/// An <see cref="InMemoryDatagramFlow"/> a test interrupts a QUIC server at: it holds the server's
/// loop in its next receive, cuts the connection after the next datagram sent, or fails the send of
/// <c>CONNECTION_CLOSE</c>. While the loop is held, a connection closed by another call has ended
/// without <c>QuicApplicationConnection.Ended</c> being cancelled yet.
/// </summary>
/// <param name="inner">The flow that carries the datagrams.</param>
internal sealed class UnitTestInterruptibleDatagramFlow(InMemoryDatagramFlow inner) : IGracefullyCutDatagramFlow, IDisposable
{
    private readonly ManualResetEventSlim released = new();
    private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool holdNextReceive;
    private volatile bool cutAfterNextSend;
    private volatile bool isCut;

    public EndPoint LocalEndPoint => inner.LocalEndPoint;

    public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

    public ReadOnlyMemory<byte> FirstDatagram => inner.FirstDatagram;

    public bool IsCut => isCut;

    public bool FailsClosingSends { get; set; }

    /// <summary>Completes once the server's loop is held.</summary>
    public Task Held => held.Task;

    public void HoldNextReceive() => holdNextReceive = true;

    public void Release() => released.Set();

    public void CutAfterNextSend() => cutAfterNextSend = true;

    public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (holdNextReceive)
        {
            holdNextReceive = false;
            held.SetResult();

            // The loop calls this on its own thread, so blocking here is what holds it.
            released.Wait(cancellationToken);
        }

        return inner.ReceiveAsync(cancellationToken);
    }

    public async ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
    {
        await inner.SendAsync(datagram, cancellationToken);
        isCut |= cutAfterNextSend;
    }

    public ValueTask SendClosingDatagramAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
        FailsClosingSends ? throw new IOException("The send failed.") : inner.SendAsync(datagram, cancellationToken);

    public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => inner.MoveToNewLocalPortAsync(cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    public void Dispose() => released.Dispose();
}
