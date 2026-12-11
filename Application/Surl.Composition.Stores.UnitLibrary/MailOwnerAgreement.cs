using Surl.Authentication;
using Surl.MailStore;

namespace Surl.Composition.Stores;

/// <summary>
/// Keeps the mail store's reached owners agreeing with the account book: when an account is added or removed
/// while the server runs (ADR-0185), and after a reset or restore changed one of the two without the other
/// (ADR-0195, decision 4). Hosts add and remove accounts concurrently, so each of the three changes both
/// under one lock and none sees another half done.
/// </summary>
internal sealed class MailOwnerAgreement
{
    private readonly AccountBook accounts;
    private readonly MailboxStore mail;

    // The account book's user names when the instance was composed.
    private readonly HashSet<string> configuredNames;

    // The configured names and every name added since, in ordinal order so owners are made in the same order every
    // run; read and written under changeLock.
    private readonly SortedSet<string> everHeldNames;
    private readonly Lock changeLock = new();

    // What ReadMailEligibleNames gave when the mail owners last agreed with the account book, or an account was last
    // added or removed through this class: the "before" of the next agreement, which a bare agreement delegate cannot
    // be handed. Read and written under changeLock.
    private IReadOnlySet<string> mailEligibleWhenLastSettled;

    /// <summary>Takes the names the account book holds now as the configured ones.</summary>
    /// <param name="accounts">The instance's account book.</param>
    /// <param name="mail">The instance's mail store.</param>
    public MailOwnerAgreement(AccountBook accounts, MailboxStore mail)
    {
        this.accounts = accounts;
        this.mail = mail;
        configuredNames = accounts.UserNames.ToHashSet(StringComparer.Ordinal);
        everHeldNames = new(configuredNames, StringComparer.Ordinal);
        mailEligibleWhenLastSettled = ReadMailEligibleNames();
    }

    /// <summary>
    /// Adds <paramref name="account"/> to the book, remembers its name, and, when it may log in on a mail scheme,
    /// gets or reaches its mail owner.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <exception cref="ArgumentException">An account of that user name exists, or a mail account is named as the
    /// shared folders' owner.</exception>
    /// <exception cref="InvalidOperationException">The new <c>INBOX</c> can get no <c>UIDVALIDITY</c>.</exception>
    public void AddAccount(Account account)
    {
        lock (changeLock)
        {
            accounts.Add(account);
            everHeldNames.Add(account.UserName);
            if (Account.MailSchemes.Any(account.MayLogInOn))
            {
                mail.AddOwner(account.UserName);
            }

            mailEligibleWhenLastSettled = ReadMailEligibleNames();
        }
    }

    /// <summary>Removes the account of <paramref name="userName"/> from the book and retires its mail owner.</summary>
    /// <param name="userName">The user name.</param>
    /// <returns>Whether an account had that name.</returns>
    public bool RemoveAccount(string userName)
    {
        lock (changeLock)
        {
            var removed = accounts.Remove(userName);
            if (removed)
            {
                mail.RetireOwner(userName);
            }

            mailEligibleWhenLastSettled = ReadMailEligibleNames();
            return removed;
        }
    }

    /// <summary>
    /// Takes the mail-eligible names of the book as it is now as the "before" of the next agreement. A reset or
    /// restore of the mail store or the accounts calls it before its own change, so a reset or restore that covered both
    /// stores, which runs no agreement, leaves the next one of either alone an exact "before".
    /// </summary>
    public void TakeTheBookAsItIsNowAsTheBefore()
    {
        lock (changeLock)
        {
            mailEligibleWhenLastSettled = ReadMailEligibleNames();
        }
    }

    /// <summary>
    /// The names of the accounts held now that may log in on a mail scheme (<see cref="Account.MailSchemes"/>).
    /// </summary>
    /// <returns>The names, compared ordinally.</returns>
    public IReadOnlySet<string> ReadMailEligibleNames() =>
        Account.MailSchemes.SelectMany(scheme => accounts.ForScheme(scheme).UserNames).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// For each name ever held, but the empty one (a Bearer token's account) and the shared folders' owner's,
    /// neither of which owns mail of its own: gets or reaches the mail owner of one the book holds that is
    /// mail-eligible or configured; retires the owner of one the book no longer holds, or that was mail-eligible
    /// when the owners last agreed and no longer qualifies; and leaves every other alone. The mail-eligible names
    /// are then taken as settled for the next agreement.
    /// </summary>
    /// <exception cref="InvalidOperationException">A new <c>INBOX</c> can get no <c>UIDVALIDITY</c>; the names
    /// before it in ordinal order are done.</exception>
    public void MakeMailOwnersAgree()
    {
        lock (changeLock)
        {
            var held = accounts.UserNames.ToHashSet(StringComparer.Ordinal);
            var mailEligible = ReadMailEligibleNames();
            foreach (var name in everHeldNames.Where(CanOwnMail))
            {
                var isHeld = held.Contains(name);
                if (isHeld && (mailEligible.Contains(name) || configuredNames.Contains(name)))
                {
                    mail.AddOwner(name);
                }
                else if (!isHeld || mailEligibleWhenLastSettled.Contains(name))
                {
                    mail.RetireOwner(name);
                }
            }

            mailEligibleWhenLastSettled = mailEligible;
        }
    }

    private static bool CanOwnMail(string name) =>
        name.Length > 0 && name != MailboxStore.SharedFolderOwnerName;
}
