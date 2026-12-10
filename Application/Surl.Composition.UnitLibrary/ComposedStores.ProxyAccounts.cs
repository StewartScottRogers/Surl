using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    private ProxyAccountStoreRegistration? proxyAccountStore;

    /// <summary>
    /// Whether any proxy account is held; <see langword="false"/> too when no proxy account store is composed. A proxy
    /// composed with proxy accounts still asks for a login when this turns <see langword="false"/>, so without
    /// <c>--allow-anonymous</c> it then lets no new client through (ADR-0132 amendment 4).
    /// </summary>
    public bool HasProxyAccounts => proxyAccounts?.HasAccounts ?? false;

    /// <summary>
    /// Adds a proxy account while the server runs, as <see cref="AccountBook.Add"/> does, publishing
    /// <see cref="StoreChange.AccountAdded"/> on <see cref="StoreKind.ProxyAccounts"/>.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <exception cref="ArgumentException">A proxy account of that user name exists.</exception>
    /// <exception cref="InvalidOperationException">No proxy account is configured, so the proxy is anonymous and stays so.</exception>
    public void AddProxyAccount(Account account) => ProxyStore().Add(account);

    /// <summary>
    /// Gives a proxy account a new password while the server runs, publishing <see cref="StoreChange.AccountRemoved"/>
    /// then <see cref="StoreChange.AccountAdded"/> on <see cref="StoreKind.ProxyAccounts"/> (ADR-0132 amendment 1).
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether a proxy account had that name; when none did, nothing changed or was published.</returns>
    /// <exception cref="InvalidOperationException">No proxy account is configured.</exception>
    public bool SetProxyAccountPassword(string userName, string password) => ProxyStore().SetPassword(userName, password);

    /// <summary>Removes a proxy account while the server runs.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether a proxy account had that name.</returns>
    /// <exception cref="InvalidOperationException">No proxy account is configured.</exception>
    public bool RemoveProxyAccount(string userName) => ProxyStore().Remove(userName);

    private IEnumerable<ISurlStore> ProxyAccountsRegistration() =>
        proxyAccounts is null ? [] : [ProxyStore()];

    private ProxyAccountStoreRegistration ProxyStore() =>
        proxyAccountStore ??= new ProxyAccountStoreRegistration(
            proxyAccounts ?? throw new InvalidOperationException("This instance holds no proxy accounts."),
            (change, name) => Publish(StoreKind.ProxyAccounts, change, name));
}
