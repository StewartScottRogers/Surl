using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The accounts every instance holds as an <see cref="ISurlStore"/> (ADR-0200 decisions 2 and 5): its reset,
/// snapshot and restore, and its <c>add_account</c>, <c>set_password</c>, <c>remove_account</c> and
/// <c>list_accounts</c> operations. The book publishes its own changes. Adding and removing an account go through
/// <see cref="MailOwnerAgreement"/>, so the mail store reaches or retires the owner (ADR-0185).
/// </summary>
internal sealed class AccountStoreRegistration : ISurlStore
{
    private readonly AccountBook book;
    private readonly MailOwnerAgreement mailOwnerAgreement;

    /// <summary>Joins <paramref name="book"/> to the composition.</summary>
    /// <param name="book">The instance's account book.</param>
    /// <param name="mailOwnerAgreement">Keeps the mail store's owners agreeing with the book.</param>
    public AccountStoreRegistration(AccountBook book, MailOwnerAgreement mailOwnerAgreement)
    {
        this.book = book;
        this.mailOwnerAgreement = mailOwnerAgreement;
        Operations = AccountBookStoreOperations.For(Add, SetPassword, Remove, () => book.UserNames);
    }

    /// <inheritdoc />
    public StoreName Name => StoreName.Accounts;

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

    /// <summary>Gets the account book.</summary>
    public AccountBook Book => book;

    /// <summary>Gets a value saying whether any account is held.</summary>
    public bool HasAccounts => book.HasAccounts;

    /// <summary>Adds an account and reaches its mail owner when it may log in on a mail scheme.</summary>
    /// <param name="account">The account.</param>
    public void Add(Account account) => mailOwnerAgreement.AddAccount(account);

    /// <summary>Removes an account and retires its mail owner.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether an account had that name.</returns>
    public bool Remove(string userName) => mailOwnerAgreement.RemoveAccount(userName);

    /// <summary>Gives an account a new password; the mail owner is untouched.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The new password, never empty.</param>
    /// <returns>Whether an account had that name; when none did, nothing changed.</returns>
    public bool SetPassword(string userName, string password)
    {
        if (!book.UserNames.Contains(userName))
        {
            return false;
        }

        book.SetPassword(userName, password);

        return true;
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        mailOwnerAgreement.TakeTheBookAsItIsNowAsTheBefore();
        book.Reset();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = book.TakeSnapshot();
        return Task.FromResult(new StoreSnapshot(0, _ =>
        {
            mailOwnerAgreement.TakeTheBookAsItIsNowAsTheBefore();
            book.Restore(snapshot);
            return Task.CompletedTask;
        }));
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}
