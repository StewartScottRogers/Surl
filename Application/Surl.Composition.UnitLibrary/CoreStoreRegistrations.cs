using Surl.Authentication;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Registers the stores every composed instance holds in a <see cref="StoreRegistry"/>: the content store with its
/// object metadata index, the mail store, the message bus and the account book, then the proxy accounts when the
/// instance has any (ADR-0200, decisions 3 and 4). <see cref="ComposedStores"/> is built from the registry alone.
/// </summary>
internal static class CoreStoreRegistrations
{
    /// <summary>
    /// Adds the core stores to <paramref name="registry"/>, the proxy accounts only when <paramref name="proxyAccounts"/> is given.
    /// </summary>
    /// <param name="registry">The registry to add to.</param>
    /// <param name="content">The content store.</param>
    /// <param name="metadataIndex">The content store's object metadata index.</param>
    /// <param name="mail">The mail store.</param>
    /// <param name="bus">The message bus.</param>
    /// <param name="accounts">The account book.</param>
    /// <param name="proxyAccounts">The proxy account book, or <see langword="null"/> when the proxies have none.</param>
    /// <param name="events">Where the proxy accounts publish their changes.</param>
    /// <param name="timeProvider">The instance's clock, which the bus store's load uses.</param>
    public static void AddTo(
        StoreRegistry registry,
        ContentStore content,
        ObjectMetadataIndex metadataIndex,
        MailboxStore mail,
        MessageBus.MessageBus bus,
        AccountBook accounts,
        AccountBook? proxyAccounts,
        ISurlEventPublisher events,
        TimeProvider timeProvider)
    {
        var mailOwnerAgreement = new MailOwnerAgreement(accounts, mail);
        registry.AddBuiltIn(new ContentStoreRegistration(content, metadataIndex));
        registry.AddBuiltIn(new MailStoreRegistration(mail, mailOwnerAgreement));
        registry.AddBuiltIn(new MessageBusStoreRegistration(bus, timeProvider));
        registry.AddBuiltIn(new AccountStoreRegistration(accounts, mailOwnerAgreement));
        if (proxyAccounts is not null)
        {
            registry.AddBuiltIn(new ProxyAccountStoreRegistration(
                proxyAccounts, (change, name) => events.Publish(new StoreChangedEvent(StoreKind.ProxyAccounts, change, name, null, null))));
        }
    }
}
