using Surl.Authentication;
using Surl.Protocol.Abstractions;
using Surl.TlsSrp;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    private TlsSrpAccounts? tlsSrpAccounts;

    /// <summary>The TLS-SRP accounts, for the tests; none unless TLS-SRP is composed.</summary>
    internal TlsSrpAccounts? TlsSrpAccounts => tlsSrpAccounts;

    private IIdentifierRandom? tlsSrpSalts;

    /// <summary>
    /// Gives a TLS-SRP account a new password while the server runs, with a fresh salt from the instance's
    /// seedable random, publishing <see cref="StoreChange.AccountRemoved"/> then <see cref="StoreChange.AccountAdded"/>
    /// on <see cref="StoreKind.TlsSrpAccounts"/> (ADR-0132 amendment 1).
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether a TLS-SRP account had that name; when none did, nothing changed or was published.</returns>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public bool SetTlsSrpAccountPassword(string userName, string password)
    {
        var (accounts, salts) = TlsSrp();
        try
        {
            accounts.SetPassword(userName, password, salts);
        }
        catch (ArgumentException)
        {
            return false;
        }

        PublishPasswordChange(StoreKind.TlsSrpAccounts, userName);

        return true;
    }

    /// <summary>
    /// Adds a TLS-SRP account while the server runs: the verifier is derived with a salt from the instance's
    /// seedable random, the password is not kept, and <see cref="StoreChange.AccountAdded"/> is published on
    /// <see cref="StoreKind.TlsSrpAccounts"/>.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password, hashed as UTF-8.</param>
    /// <exception cref="ArgumentException">A TLS-SRP account of that user name exists.</exception>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public void AddTlsSrpAccount(string userName, string password)
    {
        var (accounts, salts) = TlsSrp();
        accounts.Add(userName, password, salts);
        Publish(StoreKind.TlsSrpAccounts, StoreChange.AccountAdded, userName);
    }

    /// <summary>Removes a TLS-SRP account while the server runs.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether a TLS-SRP account had that name.</returns>
    /// <exception cref="InvalidOperationException">TLS-SRP is not configured.</exception>
    public bool RemoveTlsSrpAccount(string userName)
    {
        var isRemoved = TlsSrp().Accounts.Remove(userName);
        if (isRemoved)
        {
            Publish(StoreKind.TlsSrpAccounts, StoreChange.AccountRemoved, userName);
        }

        return isRemoved;
    }

    /// <summary>
    /// Joins the TLS-SRP accounts, composed once server TLS is, to the stores after the accounts.
    /// </summary>
    /// <param name="accounts">The accounts every handshake runs against.</param>
    /// <param name="salts">Draws the salt of an added account.</param>
    internal void JoinTlsSrpAccounts(TlsSrpAccounts accounts, IIdentifierRandom salts)
    {
        tlsSrpAccounts = accounts;
        tlsSrpSalts = salts;
        var position = controls.FindLastIndex(control => control.Store == StoreName.Accounts || control.Store == StoreName.ProxyAccounts) + 1;
        controls.Insert(position, new ComposedStoreRegistration(
            StoreKind.TlsSrpAccounts,
            _ => Run(() =>
            {
                accounts.Reset();
                Publish(StoreKind.TlsSrpAccounts, StoreChange.Reset, string.Empty);
            }),
            (_, _) =>
            {
                var snapshot = accounts.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(StoreKind.TlsSrpAccounts, 0, _ => Run(() =>
                {
                    accounts.Restore(snapshot);
                    Publish(StoreKind.TlsSrpAccounts, StoreChange.Restored, string.Empty);
                })));
            }));
    }

    private (TlsSrpAccounts Accounts, System.Security.Cryptography.RandomNumberGenerator Salts) TlsSrp() =>
        tlsSrpAccounts is { } accounts && tlsSrpSalts is { } salts
            ? (accounts, new IdentifierRandomNumberGenerator(salts))
            : throw new InvalidOperationException("This instance holds no TLS-SRP accounts.");
}
