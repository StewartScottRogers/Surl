namespace Surl.Protocol.Ssh;

/// <summary>
/// The time a connection the server closes with a <c>DISCONNECT</c> has left to close
/// (ADR-0006, section 5 and amendment 3): <see cref="Token"/> is cancelled
/// <see cref="SshProtocolServer.DisconnectWriteDeadline"/> after the first <see cref="Start"/>,
/// and never without one.
/// </summary>
/// <param name="timeProvider">The clock the deadline runs on.</param>
internal sealed class SshCloseDeadline(TimeProvider timeProvider) : IDisposable
{
    private readonly CancellationTokenSource passed = new(Timeout.InfiniteTimeSpan, timeProvider);
    private bool started;

    /// <summary>
    /// Cancelled once the deadline has passed.
    /// </summary>
    public CancellationToken Token => passed.Token;

    /// <summary>
    /// Starts the deadline; a later call leaves it as it is.
    /// </summary>
    public void Start()
    {
        if (!started)
        {
            started = true;
            passed.CancelAfter(SshProtocolServer.DisconnectWriteDeadline);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => passed.Dispose();
}
