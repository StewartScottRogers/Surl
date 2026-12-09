using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    private MailStoreRegistration? mailStoreRegistration;

    /// <summary>
    /// Whether <c>--mail-delivered-to</c> is on: SMTP then writes a <c>Delivered-To:</c> line into each
    /// stored copy. Seeding never writes one; a host that seeds for the option reads this.
    /// </summary>
    public bool MailDeliveredToEnabled => MailRegistration().DeliveredToEnabled;

    /// <summary>
    /// Delivers <paramref name="message"/> to <paramref name="recipient"/> as SMTP would, through
    /// <see cref="MailboxStore.Seed"/>, then saves the mail store, so a store on disk holds it too.
    /// Never consults the fault plan; publishes <see cref="StoreChange.Seeded"/> for each copy.
    /// </summary>
    /// <param name="recipient">The recipient as <c>RCPT TO:</c> would give it.</param>
    /// <param name="message">The message's bytes.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>How the recipient resolved, and how the delivery went.</returns>
    /// <exception cref="IOException">The store is on disk and its index cannot be written; the
    /// message stays in memory and the next save writes it.</exception>
    public Task<MailSeedResult> SeedMailAsync(string recipient, ReadOnlyMemory<byte> message, CancellationToken cancellationToken) =>
        MailRegistration().SeedAsync(recipient, message, cancellationToken);

    /// <summary>
    /// Lists an account's mailboxes with their message and unseen counts, as the IMAP server's
    /// logged-in owner sees them. Publishes nothing, asks no fault rule and changes no flag, and
    /// works on a <c>--directory</c> mail store (ADR-0164, decision 3).
    /// </summary>
    /// <param name="owner">The account name.</param>
    /// <returns><see cref="ComposedReadOutcome.Found"/> with the mailboxes in ordinal order of name, or
    /// <see cref="ComposedReadOutcome.NotFound"/> when the account owns no mailbox.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<IReadOnlyList<ComposedMailboxInfo>> ListMailboxes(string owner)
        => MailRegistration().ListMailboxes(owner);

    /// <summary>
    /// Lists one mailbox's messages (UID, size, flags, internal date) in UID order, one page at a time.
    /// Publishes nothing, asks no fault rule and changes no flag (ADR-0164, decisions 1 to 3).
    /// </summary>
    /// <param name="owner">The account name.</param>
    /// <param name="mailbox">The mailbox's name; <c>INBOX</c> in any case.</param>
    /// <param name="afterUid">The last UID seen; the page starts above it. 0 starts at the first.</param>
    /// <param name="limit">The most messages to return, 1 to 1000 (default 100).</param>
    /// <returns>The page; <see cref="ComposedReadOutcome.NotFound"/> for an unknown owner or mailbox;
    /// <see cref="ComposedReadOutcome.Refused"/> for a limit outside 1 to 1000.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="mailbox"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<ComposedMailMessagePage> ListMessages(string owner, string mailbox, uint afterUid = 0, int limit = 100)
        => MailRegistration().ListMessages(owner, mailbox, afterUid, limit);

    /// <summary>
    /// Reads one message's exact bytes with its summary. A message past <see cref="MaxReadBytes"/> is
    /// refused, never cut short. Publishes nothing, asks no fault rule and never sets <c>\Seen</c> or
    /// any other flag (ADR-0164, decisions 1 to 3).
    /// </summary>
    /// <param name="owner">The account name.</param>
    /// <param name="mailbox">The mailbox's name; <c>INBOX</c> in any case.</param>
    /// <param name="uid">The message's UID.</param>
    /// <returns>The message; <see cref="ComposedReadOutcome.NotFound"/> for an unknown owner, mailbox or UID;
    /// <see cref="ComposedReadOutcome.TooLarge"/> past the bound.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="mailbox"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">A message file of a <c>--directory</c> store cannot be read.</exception>
    public ComposedReadResult<ComposedMailMessage> ReadMessage(string owner, string mailbox, uint uid)
        => MailRegistration().ReadMessage(owner, mailbox, uid);

    /// <summary>The mail store, for the tests.</summary>
    internal MailboxStore Mail => mail;

    // The one registration of the mail store, made on the first call, which the constructor makes.
    private MailStoreRegistration MailRegistration() =>
        mailStoreRegistration ??= new(mail, mailOwnerAgreement);
}
