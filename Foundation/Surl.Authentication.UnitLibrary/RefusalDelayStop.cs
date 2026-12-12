namespace Surl.Authentication;

/// <summary>
/// Ends every login-refusal delay of the policies that share it, so a stopping server does not wait the delay out
/// (BL-2818). A delay that is ended is over, not failed: the refusal is answered at once.
/// </summary>
public sealed class RefusalDelayStop
{
    private readonly CancellationTokenSource stopped = new();

    /// <summary>
    /// Cancelled once <see cref="Stop"/> has been called.
    /// </summary>
    public CancellationToken Token => stopped.Token;

    /// <summary>
    /// Ends every refusal delay now waiting, and every one that starts later.
    /// </summary>
    public void Stop() => stopped.Cancel();
}
