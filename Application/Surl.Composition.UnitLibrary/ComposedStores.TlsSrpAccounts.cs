using Surl.Authentication;
using Surl.Protocol.Abstractions;
using Surl.TlsSrp;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    private TlsSrpAccountStoreRegistration? tlsSrpStore;

    /// <summary>The TLS-SRP accounts, for the tests; none unless TLS-SRP is composed.</summary>
    internal TlsSrpAccounts? TlsSrpAccounts => tlsSrpStore?.Accounts;

    /// <summary>
    /// Gives a TLS-SRP account a new password while the server runs, with a fresh salt from the instance's
    /// seedable random, publishing <see cref="StoreChange.AccountRemoved"/> then <see cref="StoreChange.AccountAdded"/>
    /// on <see cref="StoreKind.TlsSrpAccounts"/> (ADR-0132 amendment 1).
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether a TLS-SRP account had that name; when none did, nothing changed or was published.</returns>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public bool SetTlsSrpAccountPassword(string userName, string password) => TlsSrp().SetPassword(userName, password);

    /// <summary>
    /// Adds a TLS-SRP account while the server runs: the verifier is derived with a salt from the instance's
    /// seedable random, the password is not kept, and <see cref="StoreChange.AccountAdded"/> is published on
    /// <see cref="StoreKind.TlsSrpAccounts"/>.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password, hashed as UTF-8.</param>
    /// <exception cref="ArgumentException">A TLS-SRP account of that user name exists.</exception>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public void AddTlsSrpAccount(string userName, string password) => TlsSrp().Add(userName, password);

    /// <summary>Removes a TLS-SRP account while the server runs.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether a TLS-SRP account had that name.</returns>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public bool RemoveTlsSrpAccount(string userName) => TlsSrp().Remove(userName);

    /// <summary>
    /// Joins the TLS-SRP accounts, composed once server TLS is, to the stores after the accounts.
    /// </summary>
    /// <param name="accounts">The accounts every handshake runs against.</param>
    /// <param name="salts">Draws the salt of an added account.</param>
    internal void JoinTlsSrpAccounts(TlsSrpAccounts accounts, IIdentifierRandom salts)
    {
        var store = new TlsSrpAccountStoreRegistration(accounts, salts, (change, name) => Publish(StoreKind.TlsSrpAccounts, change, name));
        tlsSrpStore = store;
        var position = controls.FindLastIndex(control => control.Name == StoreName.Accounts || control.Name == StoreName.ProxyAccounts) + 1;
        controls.Insert(position, store);
    }

    private TlsSrpAccountStoreRegistration TlsSrp() =>
        tlsSrpStore ?? throw new InvalidOperationException("This instance holds no TLS-SRP accounts.");
}
