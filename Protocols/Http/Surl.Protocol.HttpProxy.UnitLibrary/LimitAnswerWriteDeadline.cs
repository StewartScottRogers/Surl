using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// The write deadline of the answers the proxy makes at a limit (ADR-0006 section 5 and
/// amendment 3; ADR-0088 decision 7): <c>408</c>, <c>413</c>, <c>431</c> and <c>504</c> are
/// given up on one second after the violation, and the connection is then closed, never aborted.
/// A fault rule's chosen error is no limit's answer, whatever its status, and has no deadline.
/// </summary>
internal static class LimitAnswerWriteDeadline
{
    // The proxy makes each of these only at a limit: the head timeout (408, and 504 for an
    // origin), --max-filesize (413) and --max-request-head (431).
    private static readonly HashSet<int> LimitStatusCodes = [408, 413, 431, 504];

    /// <summary>How long a limit's answer may take to write.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1);

    /// <summary>Whether the proxy's own answer with <paramref name="status"/> is a limit's.</summary>
    /// <param name="status">The answer's status.</param>
    /// <returns><see langword="true"/> for <c>408</c>, <c>413</c>, <c>431</c> and <c>504</c>.</returns>
    public static bool Covers(HttpStatus status) => LimitStatusCodes.Contains(status.Code);

    /// <summary>
    /// Writes a limit's answer within <see cref="Duration"/> on the exchange's clock. The wait is
    /// cut off at the deadline even for a write that takes no token, as a TLS close_notify.
    /// </summary>
    /// <param name="writeAsync">Writes the answer and whatever completes it, given a token the deadline cancels.</param>
    /// <param name="context">The exchange: its clock and cancellation.</param>
    /// <returns><see langword="false"/> when the deadline passed first and the answer was given up.</returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled.</exception>
    public static async Task<bool> TryWriteAsync(Func<CancellationToken, Task> writeAsync, ExchangeContext context)
    {
        using var deadline = new CancellationTokenSource(Duration, context.TimeProvider);
        using var deadlineOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, deadline.Token);
        try
        {
            await writeAsync(deadlineOrExchange.Token).WaitAsync(deadlineOrExchange.Token);

            return true;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !context.CancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>The exchange-log note for an answer given up on.</summary>
    /// <param name="answer">The answer as the note names it, such as <c>The 431</c>.</param>
    /// <returns>The note.</returns>
    public static string MissedNote(string answer) =>
        $"{answer} was not written within its {Duration.TotalSeconds}-second write deadline; the connection is closed without it.";
}
