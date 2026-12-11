using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The proxy accounts, held only when a proxy account is composed, as an <see cref="ISurlStore"/> (ADR-0170
/// decision 2, ADR-0200 decisions 2 and 5): its reset, snapshot and restore, and its <c>add_account</c>,
/// <c>set_password</c>, <c>remove_account</c> and <c>list_accounts</c> operations. The book publishes nothing,
/// so this store publishes each change on <see cref="StoreKind.ProxyAccounts"/>.
/// </summary>
internal sealed class ProxyAccountStoreRegistration : ISurlStore
{
    private readonly AccountBook book;
    private readonly Action<StoreChange, string> publish;

    /// <summary>Joins <paramref name="book"/> to the composition.</summary>
    /// <param name="book">The proxy account book.</param>
    /// <param name="publish">Publishes one change of <see cref="StoreKind.ProxyAccounts"/>, given the change and its name.</param>
    public ProxyAccountStoreRegistration(AccountBook book, Action<StoreChange, string> publish)
    {
        this.book = book;
        this.publish = publish;
        Operations = AccountBookStoreOperations.For(Add, SetPassword, Remove, () => book.UserNames);
    }

    /// <inheritdoc />
    public StoreName Name => StoreName.ProxyAccounts;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => BuiltInStoreOrder.Before(Name);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter => [];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => [];

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations { get; }

    /// <summary>Gets a value saying whether any proxy account is held.</summary>
    public bool HasAccounts => book.HasAccounts;

    /// <summary>Adds a proxy account, publishing <see cref="StoreChange.AccountAdded"/>.</summary>
    /// <param name="account">The account.</param>
    public void Add(Account account)
    {
        book.Add(account);
        publish(StoreChange.AccountAdded, account.UserName);
    }

    /// <summary>Gives a proxy account a new password, publishing <see cref="StoreChange.AccountRemoved"/> then <see cref="StoreChange.AccountAdded"/>.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether an account had that name; when none did, nothing changed or was published.</returns>
    public bool SetPassword(string userName, string password)
    {
        if (!book.UserNames.Contains(userName))
        {
            return false;
        }

        book.SetPassword(userName, password);
        publish(StoreChange.AccountRemoved, userName);
        publish(StoreChange.AccountAdded, userName);

        return true;
    }

    /// <summary>Removes a proxy account, publishing <see cref="StoreChange.AccountRemoved"/> when one had the name.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether an account had that name.</returns>
    public bool Remove(string userName)
    {
        var isRemoved = book.Remove(userName);
        if (isRemoved)
        {
            publish(StoreChange.AccountRemoved, userName);
        }

        return isRemoved;
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        book.Reset();
        publish(StoreChange.Reset, string.Empty);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = book.TakeSnapshot();
        return Task.FromResult(new StoreSnapshot(0, _ =>
        {
            book.Restore(snapshot);
            publish(StoreChange.Restored, string.Empty);
            return Task.CompletedTask;
        }));
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}
