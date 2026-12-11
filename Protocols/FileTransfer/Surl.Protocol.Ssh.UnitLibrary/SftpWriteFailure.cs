namespace Surl.Protocol.Ssh;

/// <summary>
/// A refused write: the status message the peer is sent, and the reason the operator's log is told. The reason never
/// reaches the peer, so a store's own failure may be its cause (ADR-0207).
/// </summary>
/// <param name="Message">The fixed status message the client is sent.</param>
/// <param name="Reason">Why, for the operator's log only.</param>
internal readonly record struct SftpWriteFailure(string Message, string Reason)
{
    /// <summary>Builds the failure of a store that threw; the exception's text is for the log and never the peer.</summary>
    /// <param name="message">The fixed status message the client is sent.</param>
    /// <param name="cause">The store's failure.</param>
    public SftpWriteFailure(string message, Exception cause)
        : this(message, cause.Message)
    {
    }
}
