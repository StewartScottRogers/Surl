using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the live client sessions a composed server holds in memory (SignalR connections, Socket.IO sessions, CoAP
/// observations and open block-wise uploads) to whole-instance reset, snapshot and restore on the <c>sessions</c> store
/// (ADR-0167 decisions 2 and 3; BL-2535): reset and restore end every one, so a client of one test never receives the
/// traffic of the next; snapshot holds none.
/// </summary>
public static class ConnectionSessionStoreRegistration
{
    /// <summary>
    /// Builds the entry that ends a protocol's live sessions, publishing one <see cref="StoreChange.Reset"/> or
    /// <see cref="StoreChange.Restored"/> per run named <paramref name="schemeName"/>.
    /// </summary>
    /// <param name="schemeName">The protocol's name, the name of the published change.</param>
    /// <param name="isComposed">Whether a server of the protocol is composed.</param>
    /// <param name="endSessions">Ends every live session of the protocol.</param>
    /// <param name="events">The instance's event stream.</param>
    /// <returns>The entry, or <see langword="null"/> when no server of the protocol is composed.</returns>
    public static DelegateStoreAdapter? For(string schemeName, bool isComposed, Func<Task> endSessions, ISurlEventPublisher events) =>
        !isComposed ? null :
        new(
            StoreKind.Sessions,
            _ => End(schemeName, endSessions, events, StoreChange.Reset),
            (_, _) => Task.FromResult(new TakenSnapshot(StoreKind.Sessions, 0, _ => End(schemeName, endSessions, events, StoreChange.Restored))));

    private static async Task End(string schemeName, Func<Task> endSessions, ISurlEventPublisher events, StoreChangeName change)
    {
        await endSessions();
        events.Publish(new StoreChangedEvent(StoreKind.Sessions, change, schemeName, null, null));
    }
}
