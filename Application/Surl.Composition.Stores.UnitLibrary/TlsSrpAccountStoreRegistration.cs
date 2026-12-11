using Surl.Protocol.Abstractions;
using Surl.TlsSrp;

namespace Surl.Composition.Stores;

/// <summary>
/// The TLS-SRP accounts as a store of their own (ADR-0200 decisions 2 and 5, ADR-0170): their reset, snapshot and
/// restore, their add, password-change and remove, and the <c>add_account</c>, <c>set_password</c>,
/// <c>remove_account</c> and <c>list_accounts</c> operations, described as data. A TLS-SRP account holds a salt and a
/// verifier, never a password, so no operation of this store writes or reads one back.
/// </summary>
/// <param name="accounts">The accounts every handshake runs against.</param>
/// <param name="salts">Draws the salt of an added account.</param>
/// <param name="publish">Publishes one change on <see cref="StoreKind.TlsSrpAccounts"/> for a user name or the whole store.</param>
public sealed class TlsSrpAccountStoreRegistration(
    TlsSrpAccounts accounts,
    IIdentifierRandom salts,
    Action<StoreChange, string> publish) : ISurlStore
{
    private const string UserNameArgument = "user_name";
    private const string PasswordArgument = "password";

    /// <summary>Gets the accounts every handshake runs against.</summary>
    public TlsSrpAccounts Accounts => accounts;

    /// <inheritdoc />
    public StoreName Name => StoreName.TlsSrpAccounts;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => BuiltInStoreOrder.Before(Name);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter => [];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => [];

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations =>
    [
        AddAccountOperation(),
        SetPasswordOperation(),
        RemoveAccountOperation(),
        ListAccountsOperation(),
    ];

    /// <summary>Adds an account, publishing <see cref="StoreChange.AccountAdded"/>; the password is not kept.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password, hashed as UTF-8.</param>
    /// <exception cref="ArgumentException">An account of that user name exists.</exception>
    public void Add(string userName, string password)
    {
        accounts.Add(userName, password, new IdentifierRandomNumberGenerator(salts));
        publish(StoreChange.AccountAdded, userName);
    }

    /// <summary>
    /// Gives an account a new password with a fresh salt, publishing <see cref="StoreChange.AccountRemoved"/> then
    /// <see cref="StoreChange.AccountAdded"/>.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether an account had that name; when none did, nothing changed or was published.</returns>
    public bool SetPassword(string userName, string password)
    {
        try
        {
            accounts.SetPassword(userName, password, new IdentifierRandomNumberGenerator(salts));
        }
        catch (ArgumentException)
        {
            return false;
        }

        publish(StoreChange.AccountRemoved, userName);
        publish(StoreChange.AccountAdded, userName);

        return true;
    }

    /// <summary>Removes an account, publishing <see cref="StoreChange.AccountRemoved"/> when one had the name.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether an account had that name.</returns>
    public bool Remove(string userName)
    {
        var isRemoved = accounts.Remove(userName);
        if (isRemoved)
        {
            publish(StoreChange.AccountRemoved, userName);
        }

        return isRemoved;
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        accounts.Reset();
        publish(StoreChange.Reset, string.Empty);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = accounts.TakeSnapshot();

        return Task.FromResult(new StoreSnapshot(0, _ =>
        {
            accounts.Restore(snapshot);
            publish(StoreChange.Restored, string.Empty);

            return Task.CompletedTask;
        }));
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

    private StoreOperation AddAccountOperation() => new(
        "add_account",
        StoreOperationKind.Seed,
        "Adds a TLS-SRP account; the server keeps a salt and a verifier, not the password.",
        [UserNameText("The new account's user name."), PasswordText("The password the verifier is derived from.")],
        (values, _, _) =>
        {
            AccountOperationArguments.RequireValidNewAccount(values.Text(UserNameArgument)!, values.Text(PasswordArgument)!);
            try
            {
                Add(values.Text(UserNameArgument)!, values.Text(PasswordArgument)!);
            }
            catch (ArgumentException refusal)
            {
                throw new StoreOperationRefusedException(refusal.Message);
            }

            return Task.CompletedTask;
        });

    private StoreOperation SetPasswordOperation() => new(
        "set_password",
        StoreOperationKind.Seed,
        "Gives a TLS-SRP account a new password with a fresh salt.",
        [UserNameText("The account's user name."), PasswordText("The new password.")],
        (values, writer, _) =>
        {
            AccountOperationArguments.RequireNonEmptyPassword(values.Text(PasswordArgument)!);
            writer.Flag("changed", SetPassword(values.Text(UserNameArgument)!, values.Text(PasswordArgument)!));

            return Task.CompletedTask;
        });

    private StoreOperation RemoveAccountOperation() => new(
        "remove_account",
        StoreOperationKind.Seed,
        "Removes a TLS-SRP account.",
        [UserNameText("The account's user name.")],
        (values, writer, _) =>
        {
            writer.Flag("removed", Remove(values.Text(UserNameArgument)!));

            return Task.CompletedTask;
        });

    private StoreOperation ListAccountsOperation() => new(
        "list_accounts",
        StoreOperationKind.List,
        "Lists the TLS-SRP accounts' user names, never a password, verifier or salt.",
        [],
        (_, writer, _) =>
        {
            writer.BeginList("accounts");
            foreach (var userName in accounts.TakeSnapshot().Entries.Select(entry => entry.UserName).Order(StringComparer.Ordinal))
            {
                writer.BeginItem();
                writer.Text(UserNameArgument, userName);
                writer.EndItem();
            }

            writer.EndList();

            return Task.CompletedTask;
        });

    private static StoreArgument UserNameText(string description) =>
        new(UserNameArgument, StoreArgumentType.Text, true, description);

    private static StoreArgument PasswordText(string description) =>
        new(PasswordArgument, StoreArgumentType.Text, true, description);
}
