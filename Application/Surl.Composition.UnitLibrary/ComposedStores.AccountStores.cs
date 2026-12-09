using Surl.Protocol.Abstractions;

namespace Surl.Composition;

// The proxy and TLS-SRP account stores (ADR-0170 decisions 2 and 3): each exists only when its accounts
// are composed, joins reset, snapshot and restore after the accounts (the proxy accounts first, then the
// TLS-SRP accounts), and publishes its own changes.
public sealed partial class ComposedStores
{
    private void PublishPasswordChange(StoreKind store, string userName)
    {
        Publish(store, StoreChange.AccountRemoved, userName);
        Publish(store, StoreChange.AccountAdded, userName);
    }

    private void Publish(StoreKind store, StoreChange change, string name) =>
        events.Publish(new StoreChangedEvent(store, change, name, null, null));
}
