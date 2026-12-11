using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>Reads what an instance's event stream published about its stores.</summary>
internal static class TestStoreChanges
{
    /// <summary>Takes every store change waiting on <paramref name="subscription"/>, oldest first.</summary>
    /// <param name="subscription">The subscription to drain.</param>
    /// <returns>The changes.</returns>
    public static List<StoreChangedEvent> Drain(SurlEventSubscription subscription)
    {
        List<StoreChangedEvent> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            changes.Add((StoreChangedEvent)surlEvent!);
        }

        return changes;
    }
}
