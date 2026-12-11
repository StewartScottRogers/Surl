using Surl.Authentication;
using Surl.Composition;
using Surl.Composition.Stores;

namespace Surl.Api;

/// <summary>
/// A running <see cref="SurlServer"/>'s proxy accounts, the ones the HTTP and SOCKS proxies judge
/// <c>Proxy-Authorization</c> by, apart from <see cref="SurlServer.Accounts"/> (ADR-0170, decision 4). They exist
/// only when the server was started with a proxy account (<c>-U</c> or <c>--proxy-user-file</c>); a change takes
/// effect from the next login on. Thread-safe.
/// </summary>
public sealed class SurlServerProxyAccounts
{
    private readonly ComposedStores stores;

    private readonly TextWriter log;

    internal SurlServerProxyAccounts(ComposedStores stores, TextWriter log)
    {
        this.stores = stores;
        this.log = log;
    }

    /// <summary>
    /// Adds a proxy account. Publishes a <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreKind.ProxyAccounts"/> and <see cref="Protocol.Abstractions.StoreChange.AccountAdded"/>.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password.</param>
    /// <exception cref="ArgumentNullException"><paramref name="userName"/> or <paramref name="password"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="userName"/> holds <c>:</c>, or a proxy account of that user name exists
    /// (use <see cref="SetPassword"/> to change its password).</exception>
    /// <exception cref="InvalidOperationException">The server holds no proxy accounts, so its proxies are anonymous and stay so.</exception>
    public void Add(string userName, string password)
    {
        ArgumentNullException.ThrowIfNull(userName);
        ArgumentNullException.ThrowIfNull(password);
        if (userName.Contains(':'))
        {
            throw new ArgumentException("A user name may not hold ':'.", nameof(userName));
        }

        stores.AddProxyAccount(new Account(userName, password));
    }

    /// <summary>Removes a proxy account, one given at start included.</summary>
    /// <remarks>
    /// Removing the last proxy account does not open the proxy: without <c>--allow-anonymous</c>
    /// (<see cref="SurlServerOptions.AllowAnonymous"/>) it then lets no new client through (ADR-0132 amendment 4).
    /// The removal stays allowed; <see cref="HasAccounts"/> turns <see langword="false"/> and a line
    /// <c>surl: warning: no proxy account left; without --allow-anonymous the proxy now lets no new client through</c>
    /// goes to <see cref="SurlServerOptions.Log"/>. <see cref="Add"/> lets that account in. A tunnel or relay
    /// already set up stays up.
    /// </remarks>
    /// <param name="userName">The user name.</param>
    /// <returns><see langword="true"/> when a proxy account had that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="userName"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The server holds no proxy accounts.</exception>
    public bool Remove(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);
        var isRemoved = stores.RemoveProxyAccount(userName);
        if (isRemoved && !HasAccounts)
        {
            log.WriteLine(
                "surl: warning: no proxy account left; without --allow-anonymous the proxy now lets no new client through");
        }

        return isRemoved;
    }

    /// <summary>
    /// Changes a proxy account's password, keeping every other account. Publishes
    /// <see cref="Protocol.Abstractions.StoreChange.AccountRemoved"/> then
    /// <see cref="Protocol.Abstractions.StoreChange.AccountAdded"/> on
    /// <see cref="Protocol.Abstractions.StoreKind.ProxyAccounts"/>, and never warns that no account is left.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password.</param>
    /// <exception cref="ArgumentNullException"><paramref name="userName"/> or <paramref name="password"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="password"/> is empty, or no proxy account has that user name.</exception>
    /// <exception cref="InvalidOperationException">The server holds no proxy accounts.</exception>
    public void SetPassword(string userName, string password)
    {
        ArgumentNullException.ThrowIfNull(userName);
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            throw new ArgumentException("A password may not be empty.", nameof(password));
        }

        if (!stores.SetProxyAccountPassword(userName, password))
        {
            throw new ArgumentException("No proxy account has that user name.", nameof(userName));
        }
    }

    /// <summary>
    /// Whether a proxy account is left. <see langword="false"/> means that without <c>--allow-anonymous</c>
    /// (<see cref="SurlServerOptions.AllowAnonymous"/>) the proxy lets no new client through.
    /// </summary>
    public bool HasAccounts => stores.HasProxyAccounts;
}
