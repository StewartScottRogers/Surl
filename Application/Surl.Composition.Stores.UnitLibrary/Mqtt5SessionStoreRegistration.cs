using Surl.Extended.Protocol.Mqtt5;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the sessions and pending Wills of the composed MQTT 5 brokers to whole-instance reset, snapshot and
/// restore (ADR-0159 decisions 2 and 3), after the bus (decision 3), and publishes their pending Wills as the stores
/// are saved at the stop (ADR-0093 Amendment 2026-12-22).
/// </summary>
public static class Mqtt5SessionStoreRegistration
{
    /// <summary>
    /// Builds the store that resets, snapshots and restores every broker's sessions, publishing one
    /// <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run. Its save publishes every Will
    /// still waiting out its delay and writes it to the bus's files; sessions themselves are never saved.
    /// </summary>
    /// <param name="brokers">The composed MQTT 5 brokers.</param>
    /// <param name="events">The instance's event stream.</param>
    /// <returns>The entry, or <see langword="null"/> when no broker is composed.</returns>
    public static DelegateStoreAdapter? For(IReadOnlyList<Mqtt5Broker> brokers, ISurlEventPublisher events) =>
        brokers.Count == 0
            ? null
            : new DelegateStoreAdapter(
                StoreKind.Sessions,
                _ =>
                {
                    foreach (var broker in brokers)
                    {
                        broker.ResetSessions();
                    }

                    events.Publish(new StoreChangedEvent(StoreKind.Sessions, StoreChange.Reset, string.Empty, null, null));
                    return Task.CompletedTask;
                },
                (_, _) =>
                {
                    var snapshots = brokers.Select(broker => broker.TakeSessionSnapshot()).ToList();
                    return Task.FromResult(new TakenSnapshot(
                        StoreKind.Sessions,
                        snapshots.Sum(snapshot => snapshot.ByteCount),
                        _ =>
                        {
                            for (var index = 0; index < brokers.Count; index++)
                            {
                                brokers[index].RestoreSessions(snapshots[index]);
                            }

                            events.Publish(new StoreChangedEvent(StoreKind.Sessions, StoreChange.Restored, string.Empty, null, null));
                            return Task.CompletedTask;
                        }));
                })
            {
                // The bus writes its own files and never cancels the write of a Will, so the folder and token go unused.
                SaveIntoAsync = (_, _) => Task.WhenAll(brokers.Select(broker => broker.PublishPendingWillsAtStopAsync())),
            };
}
