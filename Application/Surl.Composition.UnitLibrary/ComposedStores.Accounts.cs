using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    /// <summary>
    /// Adds an account while the server runs, as <see cref="AccountBook.Add"/> does: every scheme
    /// it may log in on judges logins with it from now on.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <remarks>
    /// An account that may log in on a mail scheme and has a name also gets its mail-store owner with an
    /// empty <c>INBOX</c>, or has its retired owner reached again (ADR-0185).
    /// </remarks>
    /// <exception cref="ArgumentException">An account of that user name exists.</exception>
    public void AddAccount(Account account) => mailOwnerAgreement.AddAccount(account);

    /// <summary>
    /// Gives an account a new password while the server runs, as <see cref="AccountBook.SetPassword"/> does:
    /// <c>AccountRemoved</c> then <c>AccountAdded</c> are published, the mail-store owner is untouched
    /// (ADR-0132 amendment 1).
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether an account had that name; when none did, nothing changed.</returns>
    public bool SetAccountPassword(string userName, string password)
    {
        if (!accounts.UserNames.Contains(userName))
        {
            return false;
        }

        accounts.SetPassword(userName, password);

        return true;
    }

    /// <summary>
    /// Removes an account while the server runs, as <see cref="AccountBook.Remove"/> does.
    /// </summary>
    /// <remarks>
    /// The account's mail-store owner is retired, keeping its mail unreached (ADR-0185 decision 2); a
    /// mail-domain mailbox account's owner stays reached and goes on receiving mail. Either way a mail view
    /// opened for the name afterwards - for a Bearer-token or directory login, or a host's mail read - holds
    /// no mailbox and no shared folder until an account of that name that may log in on a mail scheme is
    /// added again (ADR-0185 Amendment 1).
    /// </remarks>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether an account had that name.</returns>
    public bool RemoveAccount(string userName) => mailOwnerAgreement.RemoveAccount(userName);

    /// <summary>
    /// Whether any account is held; <see langword="false"/> means no account is held. It does not say whether a login
    /// is asked for: removing the last account leaves the server asking for a login wherever it did (ADR-0132
    /// amendment 5).
    /// </summary>
    public bool HasAccounts => accounts.HasAccounts;

    /// <summary>The account book, for the tests.</summary>
    internal AccountBook Accounts => accounts;

    private Task<TakenSnapshot> TakeAccountSnapshotAsync(long maxBytes, CancellationToken cancellationToken)
    {
        var snapshot = accounts.TakeSnapshot();
        return Task.FromResult(new TakenSnapshot(StoreKind.Accounts, 0, _ => Run(() => accounts.Restore(snapshot))));
    }

    private ComposedStoreRegistration AccountsRegistration() =>
        new(StoreKind.Accounts, _ => Run(accounts.Reset), TakeAccountSnapshotAsync);
}
