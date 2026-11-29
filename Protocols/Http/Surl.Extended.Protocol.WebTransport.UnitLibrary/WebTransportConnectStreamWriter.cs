namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// The one-at-a-time order of the writes on a session's <c>CONNECT</c> stream (ADR-0006 amendment 4,
/// decision 5): <c>Surl.Quic</c> queues a large write in pieces and does not serialize a stream's
/// writers, so each write takes its turn here and none is queued behind part of another's frame.
/// </summary>
/// <remarks>
/// A write once begun is cut off only by <see cref="Abandon"/>, after which no write begins: a caller
/// that stops waiting for its write leaves it running, so the stream is never left with part of a
/// frame that something else could follow.
/// </remarks>
internal sealed class WebTransportConnectStreamWriter
{
    // Neither holds a timer or a wait handle, so there is nothing to dispose; a write may outlive its caller.
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly CancellationTokenSource abandonment = new();

    /// <summary>Waits for the stream's turn, then runs <paramref name="write"/> to its end.</summary>
    /// <param name="write">The write; its token is cancelled by <see cref="Abandon"/> alone.</param>
    /// <param name="cancellationToken">Stops the wait: for the turn, so <paramref name="write"/> never begins, or for a begun write, which runs on.</param>
    /// <returns>A task that completes when the write has ended, or at once after <see cref="Abandon"/>, having written nothing.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task WriteAsync(Func<CancellationToken, Task> write, CancellationToken cancellationToken)
    {
        await turn.WaitAsync(cancellationToken);
        await RunInTurnAsync(write).WaitAsync(cancellationToken);
    }

    /// <summary>Cuts off the write under way, if any, and lets no later one begin.</summary>
    public void Abandon() => abandonment.Cancel();

    /// <summary><see cref="Abandon"/>, then waits until the write that was under way has ended.</summary>
    /// <returns>A task that completes when nothing writes on the stream through this any more.</returns>
    public async Task StopAsync()
    {
        Abandon();
        await turn.WaitAsync(CancellationToken.None);
        turn.Release();
    }

    private async Task RunInTurnAsync(Func<CancellationToken, Task> write)
    {
        try
        {
            abandonment.Token.ThrowIfCancellationRequested();
            await write(abandonment.Token);
        }
        catch (OperationCanceledException) when (abandonment.IsCancellationRequested)
        {
            // Abandoned: nothing more of it is queued.
        }
        finally
        {
            turn.Release();
        }
    }
}
