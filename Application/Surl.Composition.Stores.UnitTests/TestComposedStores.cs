using Surl.Authentication;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>Builds a <see cref="ComposedStores"/> over the core stores a test gives it and any further stores.</summary>
internal static class TestComposedStores
{
    /// <summary>The four stores every instance holds, in the order a reset visits them first.</summary>
    public static IReadOnlyList<StoreName> CoreStoreOrder { get; } = [StoreName.Content, StoreName.Mail, StoreName.Bus, StoreName.Accounts];

    /// <summary>Registers the core stores, then each of <paramref name="additionalRegistrations"/>, and builds the stores over them.</summary>
    public static ComposedStores Create(
        ContentStore content,
        ObjectMetadataIndex metadataIndex,
        MailboxStore mail,
        MessageBus.MessageBus bus,
        AccountBook accounts,
        long maxSnapshotBytes = ComposedStores.DefaultMaxSnapshotBytes,
        IReadOnlyList<ISurlStore>? additionalRegistrations = null,
        AccountBook? proxyAccounts = null,
        ISurlEventPublisher? events = null)
    {
        var registry = new StoreRegistry();
        CoreStoreRegistrations.AddTo(registry, content, metadataIndex, mail, bus, accounts, proxyAccounts, events ?? DiscardingSurlEventPublisher.Instance, TimeProvider.System);
        foreach (var store in additionalRegistrations ?? [])
        {
            registry.AddBuiltIn(store);
        }

        return new ComposedStores(registry, maxSnapshotBytes);
    }
}
