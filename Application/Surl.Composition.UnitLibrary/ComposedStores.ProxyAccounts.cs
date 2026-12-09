using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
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
    public void AddProxyAccount(Account account)
    {
        ProxyBook().Add(account);
        Publish(StoreKind.ProxyAccounts, StoreChange.AccountAdded, account.UserName);
    }

    /// <summary>
    /// Gives a proxy account a new password while the server runs, publishing <see cref="StoreChange.AccountRemoved"/>
    /// then <see cref="StoreChange.AccountAdded"/> on <see cref="StoreKind.ProxyAccounts"/> (ADR-0132 amendment 1).
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether a proxy account had that name; when none did, nothing changed or was published.</returns>
    /// <exception cref="InvalidOperationException">No proxy account is configured.</exception>
    public bool SetProxyAccountPassword(string userName, string password)
    {
        var book = ProxyBook();
        if (!book.UserNames.Contains(userName))
        {
            return false;
        }

        book.SetPassword(userName, password);
        PublishPasswordChange(StoreKind.ProxyAccounts, userName);

        return true;
    }

    /// <summary>Removes a proxy account while the server runs.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether a proxy account had that name.</returns>
    /// <exception cref="InvalidOperationException">No proxy account is configured.</exception>
    public bool RemoveProxyAccount(string userName)
    {
        var isRemoved = ProxyBook().Remove(userName);
        if (isRemoved)
        {
            Publish(StoreKind.ProxyAccounts, StoreChange.AccountRemoved, userName);
        }

        return isRemoved;
    }

    private IEnumerable<ComposedStoreRegistration> ProxyAccountsRegistration()
    {
        if (proxyAccounts is not { } book)
        {
            yield break;
        }

        yield return new ComposedStoreRegistration(
            StoreKind.ProxyAccounts,
            _ => Run(() =>
            {
                book.Reset();
                Publish(StoreKind.ProxyAccounts, StoreChange.Reset, string.Empty);
            }),
            (_, _) =>
            {
                var snapshot = book.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(StoreKind.ProxyAccounts, 0, _ => Run(() =>
                {
                    book.Restore(snapshot);
                    Publish(StoreKind.ProxyAccounts, StoreChange.Restored, string.Empty);
                })));
            });
    }

    private AccountBook ProxyBook() =>
        proxyAccounts ?? throw new InvalidOperationException("This instance holds no proxy accounts.");
}
