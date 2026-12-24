using System.Net;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// A started listener that accepts stream-oriented connections (ADR-0004, section 6).
/// Disposing it stops listening; connections already accepted are unaffected.
/// </summary>
public interface IConnectionListener : IAsyncDisposable
{
    /// <summary>
    /// The listen URL, with <see cref="ListenUrl.BoundPort"/> set.
    /// </summary>
    ListenUrl ListenUrl { get; }

    /// <summary>
    /// Every endpoint the listener bound.
    /// </summary>
    IReadOnlyList<EndPoint> BoundEndPoints { get; }

    /// <summary>
    /// Waits for the next connection.
    /// </summary>
    /// <param name="cancellationToken">Cuts the wait off with <see cref="OperationCanceledException"/>.</param>
    /// <returns>The accepted connection.</returns>
    ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Asks the listener to report each connection it closes unanswered because its peer is not one it admits
    /// (ADR-0218, decision 6). The serving engine calls it once, after the listener starts and before it accepts.
    /// The default does nothing: a listener that admits every peer reports none.
    /// </summary>
    /// <param name="report">Called with the peer (<see langword="null"/> when it could not be read) and a
    /// <see cref="PeerRefusedEvent"/> reason, once for each refused connection.</param>
    void ReportRefusedPeersTo(Action<EndPoint?, string> report)
    {
    }

    /// <summary>
    /// Asks the listener to report each connection it drops before <see cref="AcceptAsync"/> hands it out: the
    /// client was gone before it could be made into a connection, the accept failed for that client alone
    /// (ADR-0022), or it was accepted as the listener stopped. The serving engine calls it once, after the
    /// listener starts and before it accepts, and notes each report. The default does nothing: a listener that
    /// drops none reports none. A peer not admitted goes to <see cref="ReportRefusedPeersTo"/> instead.
    /// </summary>
    /// <param name="report">Called once for each dropped connection, with why, for the operator's log.</param>
    void ReportDroppedConnectionsTo(Action<string> report)
    {
    }
}
