using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SocketIo;

/// <summary>
/// The write deadline of a WebSocket Close made at a limit (ADR-0006, section 5 and amendment 3): one
/// second from the violation, on the exchange's clock, for the bytes queued ahead, the Close and the
/// completion of writes. Any other end gets no deadline.
/// </summary>
internal sealed class SocketIoLimitCloseDeadline : IDisposable
{
    /// <summary>
    /// How long a limit's Close may take, from the violation.
    /// </summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource passed;
    private readonly CancellationTokenSource passedOrExchange;

    /// <summary>
    /// Creates a deadline that has not started.
    /// </summary>
    /// <param name="context">The exchange: its clock and cancellation.</param>
    public SocketIoLimitCloseDeadline(ExchangeContext context)
    {
        passed = new CancellationTokenSource(Timeout.InfiniteTimeSpan, context.TimeProvider);
        passedOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, passed.Token);
    }

    /// <summary>
    /// Cancelled when the exchange is, or when a started deadline passes.
    /// </summary>
    public CancellationToken WriteToken => passedOrExchange.Token;

    /// <summary>
    /// Whether a started deadline has passed.
    /// </summary>
    public bool HasPassed => passed.IsCancellationRequested;

    /// <summary>
    /// Starts the deadline when <paramref name="end"/> is a limit's; call it as soon as the end is
    /// decided.
    /// </summary>
    public void StartFor(SocketIoSessionEnd end)
    {
        if (end.IsForALimit)
        {
            passed.CancelAfter(Duration);
        }
    }

    /// <summary>
    /// Runs <paramref name="write"/> with <see cref="WriteToken"/>, unless the deadline has passed.
    /// The wait is given up when the deadline passes, even for a call that takes no token, as a TLS
    /// close_notify. An exchange cancellation does not give it up: it is left to cancel the call
    /// itself, so nothing else is written while that call is still pending.
    /// </summary>
    /// <exception cref="OperationCanceledException">The deadline passed, or the call was cancelled.</exception>
    public async Task WriteAsync(Func<CancellationToken, ValueTask> write)
    {
        passed.Token.ThrowIfCancellationRequested();

        // Resumes on a later turn, so the cancellation reaches the abandoned call before this deadline is disposed.
        await write(WriteToken).AsTask().WaitAsync(passed.Token).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        passedOrExchange.Dispose();
        passed.Dispose();
    }
}
