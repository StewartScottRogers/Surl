namespace Surl.Extended.Protocol.Amqp1;

/// <summary>
/// Every <c>close</c> carrying an error (Part 2 section 2.4.3), each on a one-second write deadline
/// (ADR-0006 section 5 and its amendment 3). The deadline runs on <see cref="Surl.Protocol.Abstractions.ExchangeContext.TimeProvider"/> from the
/// violation. It covers the wait for both gates, whatever is being written ahead of the <c>close</c>, the
/// <c>close</c> and the completion of writes. A <c>close</c> that misses it is given up on: the writes
/// still pending are cancelled, the miss is noted, and the connection ends without an abort.
/// </summary>
public sealed partial class Amqp1ContainerConnection
{
    /// <summary>
    /// How long a <c>close</c> carrying an error may take, from the violation to the completion of writes
    /// (ADR-0006 section 5 and its amendment 3).
    /// </summary>
    public static readonly TimeSpan ErrorCloseWriteDeadline = TimeSpan.FromSeconds(1);

    /// <summary>The <c>description</c> of the <c>close</c> written when the exchange is cancelled for a limit.</summary>
    public const string LimitCloseDescription = "an exchange limit was reached";

    // ADR-0107 decision 7: --max-time once open has been exchanged is close with
    // amqp:resource-limit-exceeded, whose deadline alone cuts it off since the exchange's token is cancelled.
    private async Task CloseForALimitAsync()
    {
        closed = true;
        var error = Error(Amqp1ErrorCondition.ResourceLimitExceeded, LimitCloseDescription);
        if (await CloseWithinDeadlineAsync(cutOff => WriteCloseAsync(null, error, cutOff), CancellationToken.None))
        {
            context.Log.Note($"The exchange was cancelled for a limit; closed with {error.Condition.Value}: {error.Description}.");
        }
    }

    // A close decided between frames. The pump writes under the state gate, so nothing it sends can follow
    // the close; the wait for that gate counts against the deadline.
    private async ValueTask CloseUnderGateAsync(Amqp1Error error)
    {
        NoteErrorClose(error);
        await CloseWithinDeadlineAsync(
            async cutOff =>
            {
                await stateGate.WaitAsync(cutOff);
                try
                {
                    closed = true;
                    await WriteCloseAsync(null, error, cutOff);
                }
                finally
                {
                    stateGate.Release();
                }
            },
            CancellationToken);
    }

    // A close decided under the state gate, after openFirst when the container has not yet sent its open;
    // never goes on.
    private async ValueTask<bool> CloseWithErrorAsync(Amqp1Error error, Amqp1Open? openFirst = null)
    {
        closed = true;
        NoteErrorClose(error);
        await CloseWithinDeadlineAsync(cutOff => WriteCloseAsync(openFirst, error, cutOff), CancellationToken);
        return false;
    }

    private void NoteErrorClose(Amqp1Error error) => context.Log.Note($"Closed with {error.Condition.Value}: {error.Description}.");

    // Runs a close under a deadline starting now; true when it finished, false when it missed the
    // deadline. A cancellation of the exchange escapes.
    private async Task<bool> CloseWithinDeadlineAsync(Func<CancellationToken, Task> closeAsync, CancellationToken exchange)
    {
        using var deadline = new CancellationTokenSource(ErrorCloseWriteDeadline, context.TimeProvider);
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(exchange, deadline.Token);
        try
        {
            await closeAsync(cutOff.Token);
            return true;
        }
        catch (OperationCanceledException) when (!exchange.IsCancellationRequested)
        {
            // A delivery stalled ahead of the close holds the state gate until its write is cancelled.
            await writesCancellation.CancelAsync();
            context.Log.Note("The close was not written within its one-second write deadline; the connection is closed without it.");
            return false;
        }
    }

    // Then the end of the outgoing stream. A TLS close_notify takes no token, so that wait is cut off too.
    private async Task WriteCloseAsync(Amqp1Open? openFirst, Amqp1Error error, CancellationToken cutOff)
    {
        if (openFirst is not null)
        {
            await WriteFrameAsync(Amqp1Frame.Carrying(0, openFirst), cutOff);
        }

        await WriteFrameAsync(Amqp1Frame.Carrying(0, new Amqp1Close(error)), cutOff);
        await connection.CompleteWritesAsync(cutOff).AsTask().WaitAsync(cutOff);
    }
}
