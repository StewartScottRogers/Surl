namespace Surl.Extended.Protocol.Amqp0;

/// <summary>
/// The one second the broker's own <c>connection.close</c> has, from the violation, on the exchange's
/// clock (ADR-0006 section 5 and amendment 3): writing what is queued ahead of it and the close, the
/// wait for <c>close-ok</c> and the completion of writes. Past it every write is given up on and the
/// connection ends without an abort.
/// </summary>
internal sealed partial class Amqp0BrokerConnection
{
    private static readonly TimeSpan CloseDeadline = TimeSpan.FromSeconds(1);

    // Cancels every write but the heartbeats' and the forced close's: with the exchange, and at the close's deadline.
    private readonly CancellationTokenSource writingCancellation;
    private CancellationTokenSource? closeDeadline;
    private CancellationTokenRegistration cancelWritingAtCloseDeadline;

    private void StartCloseDeadline()
    {
        closeDeadline = new CancellationTokenSource(CloseDeadline, context.TimeProvider);
        cancelWritingAtCloseDeadline = closeDeadline.Token.Register(writingCancellation.Cancel);
    }

    // What was queued is written out. After the broker's connection.close the writes are then
    // completed, unless the deadline has passed with everything written (no close-ok came).
    private async Task FinishWritingAsync()
    {
        try
        {
            await outboundPumping;
            if (closeDeadline is { IsCancellationRequested: false })
            {
                await CompleteWritesAfterCloseAsync();
            }
        }
        catch (OperationCanceledException) when (closeDeadline is not null && !context.CancellationToken.IsCancellationRequested)
        {
            NoteMissedCloseDeadline();
        }
    }

    private async Task CompleteWritesAfterCloseAsync()
    {
        try
        {
            // A TLS close_notify takes no token, so the wait for the half-close is cut off itself.
            await connection.CompleteWritesAsync(writingCancellation.Token).AsTask().WaitAsync(writingCancellation.Token);
        }
        catch (IOException exception)
        {
            context.Log.Note($"The writes after connection.close could not be completed ({exception.Message}).");
        }
    }

    private void NoteMissedCloseDeadline() =>
        context.Log.Note($"The writes did not end within the connection.close's {CloseDeadline.TotalSeconds}-second write deadline.");

    private void DisposeWritingCancellationAndCloseDeadline()
    {
        // Waits for a deadline firing now, so it never cancels a disposed source.
        cancelWritingAtCloseDeadline.Dispose();
        closeDeadline?.Dispose();
        writingCancellation.Dispose();
    }
}
