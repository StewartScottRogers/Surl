using System.Globalization;
using System.Text;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The mail store as its own <see cref="ISurlStore"/> (ADR-0200, decisions 2, 3 and 5): its reset, snapshot and
/// restore, its declared agreement with the accounts (ADR-0195, decision 4), and its <c>deliver</c>,
/// <c>list_mailboxes</c>, <c>list_messages</c> and <c>read_message</c> operations, described as data. The typed
/// members of <c>ComposedStores</c> forward to the members here, so the typed call and the operation by name
/// are one code path.
/// </summary>
public sealed class MailStoreRegistration : ISurlStore
{
    private const int DefaultPageLimit = 100;
    private const long MaxCopiedBytes = 1L << 40;
    private readonly MailboxStore mail;
    private readonly MailOwnerAgreement ownerAgreement;

    /// <summary>Joins the mail store to the agreement that keeps its owners the accounts' owners.</summary>
    /// <param name="mail">The instance's mail store.</param>
    /// <param name="ownerAgreement">Makes the mail owners agree with the account book.</param>
    internal MailStoreRegistration(MailboxStore mail, MailOwnerAgreement ownerAgreement)
    {
        this.mail = mail;
        this.ownerAgreement = ownerAgreement;
    }

    /// <inheritdoc />
    public StoreName Name => StoreName.Mail;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => BuiltInStoreOrder.Before(Name);

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter => [StoreName.Bus];

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => [new StoreAgreement(StoreName.Accounts, AgreeMailOwnersWithAccountsAsync)];

    /// <inheritdoc />
    public string? FolderName => null;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations =>
    [
        new StoreOperation(
            "deliver",
            StoreOperationKind.Seed,
            "Delivers a message to a recipient as SMTP would and saves the mail store; writes how the recipient resolved and how the delivery went.",
            [
                new StoreArgument("recipient", StoreArgumentType.Text, true, "The recipient as RCPT TO would give it."),
                new StoreArgument("message", StoreArgumentType.Bytes, true, "The message's bytes."),
            ],
            DeliverAsync),
        new StoreOperation(
            "list_mailboxes",
            StoreOperationKind.List,
            "Lists an account's mailboxes with their message and unseen counts.",
            [new StoreArgument("owner", StoreArgumentType.Text, true, "The account name.")],
            ListMailboxesAsync),
        new StoreOperation(
            "list_messages",
            StoreOperationKind.List,
            "Lists one mailbox's messages in UID order, one page at a time; flags is a bit set (1 seen, 2 answered, 4 flagged, 8 deleted, 16 draft).",
            [
                new StoreArgument("owner", StoreArgumentType.Text, true, "The account name."),
                new StoreArgument("mailbox", StoreArgumentType.Text, true, "The mailbox's name; INBOX in any case."),
                new StoreArgument("after_uid", StoreArgumentType.Integer, false, "The last UID seen; the page starts above it. 0 starts at the first."),
                new StoreArgument("limit", StoreArgumentType.Integer, false, "The most messages to return, 1 to 1000 (default 100)."),
            ],
            ListMessagesAsync),
        new StoreOperation(
            "read_message",
            StoreOperationKind.Read,
            "Reads one message's exact bytes with its summary, without setting any flag.",
            [
                new StoreArgument("owner", StoreArgumentType.Text, true, "The account name."),
                new StoreArgument("mailbox", StoreArgumentType.Text, true, "The mailbox's name; INBOX in any case."),
                new StoreArgument("uid", StoreArgumentType.Integer, true, "The message's UID."),
            ],
            ReadMessageAsync),
    ];

    /// <summary>Whether <c>--mail-delivered-to</c> is on.</summary>
    public bool DeliveredToEnabled => mail.DeliveredToEnabled;

    /// <summary>The mail store this store resets and snapshots.</summary>
    public MailboxStore Mail => mail;

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        ownerAgreement.TakeTheBookAsItIsNowAsTheBefore();
        mail.Reset();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var snapshot = mail.TakeSnapshot();
        return Task.FromResult(new StoreSnapshot(snapshot.ByteCount, _ =>
        {
            ownerAgreement.TakeTheBookAsItIsNowAsTheBefore();
            mail.Restore(snapshot);
            return Task.CompletedTask;
        }));
    }

    /// <summary>
    /// Builds the mail store over the files its <see cref="StoreLoadContext.Folder"/> holds
    /// (<c>index</c> and <c>messages/</c> in <c>&lt;data directory&gt;/.surl/mail</c>, ADR-0200 decision 2): the same
    /// mailboxes and messages the start loads, empty when the folder holds none. A folder on the content file system is read and
    /// saved to in place, so what is delivered after the start reaches <c>--directory</c>; any other folder is copied
    /// into memory first.
    /// </summary>
    /// <param name="context">The folders to read from.</param>
    /// <param name="settings">The command-line options the store is built with, read by the caller.</param>
    /// <param name="accountNames">Every configured account's user name.</param>
    /// <param name="timeProvider">The clock for internal dates and <c>UIDVALIDITY</c>.</param>
    /// <param name="events">The instance's event stream.</param>
    /// <param name="faults">The instance's fault plan.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="mailDomains">The mail domains and mailboxes recipients are resolved against; none without <c>--mail-domain</c>.</param>
    /// <returns>The store.</returns>
    /// <exception cref="StoreLoadException">A file cannot be read or is not a mail store; the start answers it with exit 37.</exception>
    /// <exception cref="MailRouteException">A mail route the store refuses; an option mistake, told apart from a file
    /// failure by its type, and described for exit 2 by the caller.</exception>
    public static async Task<MailboxStore> LoadAsync(
        StoreLoadContext context,
        MailStoreSettings settings,
        IReadOnlyList<string> accountNames,
        TimeProvider timeProvider,
        ISurlEventPublisher events,
        IFaultPlan faults,
        CancellationToken cancellationToken,
        MailDomainConfiguration? mailDomains = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        Func<MailStoreFiles?, Func<string, string>, Task<MailboxStore>> build = (files, realPathOf) =>
            BuildAsync(files, realPathOf, settings, accountNames, timeProvider, events, faults, mailDomains, cancellationToken);
        if (context.Folder is ContentFileSystemStoreFolder folder)
        {
            // The files the mail store saves to are the folder's own, so a delivery after the start reaches --directory.
            return await build(folder.IsDurable ? new MailStoreFiles(folder.FileSystem, folder.RootPath) : null, path => path);
        }

        var memory = new InMemoryContentFileSystem(timeProvider, MaxCopiedBytes);
        var virtualMailPath = Path.Join(InMemoryContentFileSystem.RootPath, ContentFileSystemStoreFolder.StateFolderName, StoreFolderNames.Mail);
        await CopyFolderAsync(context.Folder, string.Empty, memory, virtualMailPath, cancellationToken);
        return await build(new MailStoreFiles(memory, virtualMailPath), path => context.Folder.Description + path[virtualMailPath.Length..]);
    }

    private static async Task<MailboxStore> BuildAsync(
        MailStoreFiles? files,
        Func<string, string> realPathOf,
        MailStoreSettings settings,
        IReadOnlyList<string> accountNames,
        TimeProvider timeProvider,
        ISurlEventPublisher events,
        IFaultPlan faults,
        MailDomainConfiguration? mailDomains,
        CancellationToken cancellationToken)
    {
        try
        {
            if (files is null)
            {
                return new MailboxStore(
                    accountNames, settings.AllowAnonymous, timeProvider, settings.MaxUploadBytes, mailDomains: mailDomains, events: events, faults: faults)
                {
                    DeliveredToEnabled = settings.DeliveredTo,
                };
            }

            return await MailboxStore.LoadAsync(
                files,
                accountNames,
                settings.AllowAnonymous,
                timeProvider,
                settings.MaxUploadBytes,
                mailDomains: mailDomains,
                events: events,
                faults: faults,
                deliveredToEnabled: settings.DeliveredTo,
                cancellationToken: cancellationToken);
        }
        catch (MailStoreLoadException failure)
        {
            throw new StoreLoadException(realPathOf(failure.FilePath), failure.Message);
        }
    }

    private static async Task CopyFolderAsync(
        IStoreFolder folder, string folderPath, InMemoryContentFileSystem memory, string memoryPath, CancellationToken cancellationToken)
    {
        memory.CreateDirectory(memoryPath);
        foreach (var name in await folder.ListAsync(folderPath, cancellationToken))
        {
            var relative = folderPath.Length == 0 ? name : $"{folderPath}/{name}";
            var memoryEntryPath = Path.Join(memoryPath, name);
            if (await ReadFileAsync(folder, relative, cancellationToken) is { } bytes)
            {
                await using var target = memory.CreateFileForAsyncWrite(memoryEntryPath);
                await target.WriteAsync(bytes, cancellationToken);
            }
            else
            {
                await CopyFolderAsync(folder, relative, memory, memoryEntryPath, cancellationToken);
            }
        }
    }

    private static async Task<byte[]?> ReadFileAsync(IStoreFolder folder, string relative, CancellationToken cancellationToken)
    {
        byte[]? content = null;
        try
        {
            await using var source = await folder.OpenReadAsync(relative, cancellationToken);
            if (source is not null)
            {
                using var bytes = new MemoryStream();
                await source.CopyToAsync(bytes, cancellationToken);
                content = bytes.ToArray();
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            throw new StoreLoadException(Path.Join(folder.Description, relative), failure.Message);
        }

        return content;
    }

    /// <inheritdoc />
    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Delivers a message as SMTP would, then saves the mail store, also when the call is cancelled.</summary>
    /// <param name="recipient">The recipient as <c>RCPT TO:</c> would give it.</param>
    /// <param name="message">The message's bytes.</param>
    /// <param name="cancellationToken">Not used: once the message is delivered, the save is never cancelled.</param>
    /// <returns>How the recipient resolved, and how the delivery went.</returns>
    public async Task<MailSeedResult> SeedAsync(string recipient, ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
    {
        var result = mail.Seed(recipient, message.Span);
        await mail.SaveChangesAsync(CancellationToken.None);
        return result;
    }

    /// <summary>Lists an account's mailboxes with their counts.</summary>
    /// <param name="owner">The account name.</param>
    /// <returns>The mailboxes in ordinal order of name, or not found when the account owns none.</returns>
    public ComposedReadResult<IReadOnlyList<ComposedMailboxInfo>> ListMailboxes(string owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var view = mail.ViewFor(owner);
        List<ComposedMailboxInfo> boxes = [];
        foreach (var name in mail.ListMailboxes(view))
        {
            _ = mail.ReadMailbox(view, name, out var snapshot);
            boxes.Add(new(snapshot!.Name, snapshot.Messages.Count, snapshot.Messages.Count(message => !message.Flags.HasFlag(MailFlags.Seen)), snapshot.UidValidity, snapshot.Use));
        }

        return boxes.Count == 0
            ? ComposedReadResult<IReadOnlyList<ComposedMailboxInfo>>.Failed(ComposedReadOutcome.NotFound, $"No mailboxes for {owner}.")
            : ComposedReadResult<IReadOnlyList<ComposedMailboxInfo>>.Of(boxes);
    }

    /// <summary>Lists one mailbox's messages in UID order, one page at a time.</summary>
    /// <param name="owner">The account name.</param>
    /// <param name="mailbox">The mailbox's name; <c>INBOX</c> in any case.</param>
    /// <param name="afterUid">The last UID seen; the page starts above it.</param>
    /// <param name="limit">The most messages to return, 1 to 1000.</param>
    /// <returns>The page, not found for an unknown owner or mailbox, or refused for a limit outside 1 to 1000.</returns>
    public ComposedReadResult<ComposedMailMessagePage> ListMessages(string owner, string mailbox, uint afterUid, int limit)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(mailbox);
        if (limit is < 1 or > 1000)
        {
            return ComposedReadResult<ComposedMailMessagePage>.Failed(ComposedReadOutcome.Refused, "The limit must be 1 to 1000.");
        }

        if (mail.ReadMailbox(mail.ViewFor(owner), mailbox, out var snapshot) != MailStoreOutcome.Succeeded)
        {
            return ComposedReadResult<ComposedMailMessagePage>.Failed(ComposedReadOutcome.NotFound, $"No mailbox {mailbox} for {owner}.");
        }

        var after = snapshot!.Messages.Where(message => message.Uid > afterUid).ToList();
        var page = after.Take(limit).Select(Summarize).ToList();
        return ComposedReadResult<ComposedMailMessagePage>.Of(new(page, after.Count > limit));
    }

    /// <summary>Reads one message's exact bytes with its summary, refusing one past <see cref="StoreReadLimit.MaxReadBytes"/>.</summary>
    /// <param name="owner">The account name.</param>
    /// <param name="mailbox">The mailbox's name; <c>INBOX</c> in any case.</param>
    /// <param name="uid">The message's UID.</param>
    /// <returns>The message, not found for an unknown owner, mailbox or UID, or too large past the bound.</returns>
    public ComposedReadResult<ComposedMailMessage> ReadMessage(string owner, string mailbox, uint uid)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(mailbox);
        var view = mail.ViewFor(owner);
        _ = mail.ReadMailbox(view, mailbox, out var snapshot);
        var found = snapshot?.Messages.Cast<MailMessageSummary?>().FirstOrDefault(message => message!.Value.Uid == uid);
        if (found is null)
        {
            return ComposedReadResult<ComposedMailMessage>.Failed(ComposedReadOutcome.NotFound, $"No message {uid} in {mailbox} for {owner}.");
        }

        var summary = Summarize(found.Value);
        if (summary.Size > StoreReadLimit.MaxReadBytes)
        {
            return ComposedReadResult<ComposedMailMessage>.Failed(ComposedReadOutcome.TooLarge, $"Message {uid} is {summary.Size} bytes; a read returns at most {StoreReadLimit.MaxReadBytes}.");
        }

        _ = mail.FetchMessage(view, mailbox, uid, out var bytes);
        return ComposedReadResult<ComposedMailMessage>.Of(new(summary, bytes.ToArray()));
    }

    private static ComposedMailMessageSummary Summarize(MailMessageSummary message) =>
        new(message.Uid, message.Size, message.Flags, message.InternalDate);

    // A read that finds nothing, or is refused, is the store's own refusal, carrying the typed member's reason.
    private static T Found<T>(ComposedReadResult<T> result) =>
        result.IsFound ? result.Value! : throw new StoreOperationRefusedException(result.Reason!);

    private static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        foreach (var letter in name)
        {
            if (char.IsUpper(letter) && text.Length > 0)
            {
                text.Append('_');
            }

            text.Append(char.ToLowerInvariant(letter));
        }

        return text.ToString();
    }

    private static void WriteSummary(IStoreResultWriter writer, ComposedMailMessageSummary summary)
    {
        writer.Number("uid", summary.Uid);
        writer.Number("size", summary.Size);
        writer.Number("flags", (long)summary.Flags);
        writer.Text("internal_date", summary.InternalDate.ToString("O", CultureInfo.InvariantCulture));
    }

    // The agreement as this registration declares it (ADR-0200, decision 3); ComposedStores runs it after a reset
    // or restore that covered exactly one of the two stores.
    private Task AgreeMailOwnersWithAccountsAsync(CancellationToken cancellationToken)
    {
        ownerAgreement.MakeMailOwnersAgree();
        return Task.CompletedTask;
    }

    private async Task DeliverAsync(StoreArgumentValues values, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var result = await SeedAsync(values.Text("recipient")!, values.Bytes("message"), cancellationToken);
        writer.Text("recipient", SnakeCase(result.Recipient.ToString()));
        writer.Text("delivery", result.Delivery is { } delivery ? SnakeCase(delivery.ToString()) : null);
    }

    private Task ListMailboxesAsync(StoreArgumentValues values, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        writer.BeginList("mailboxes");
        foreach (var box in Found(ListMailboxes(values.Text("owner")!)))
        {
            writer.BeginItem();
            writer.Text("name", box.Name);
            writer.Number("message_count", box.MessageCount);
            writer.Number("unseen_count", box.UnseenCount);
            writer.Number("uid_validity", box.UidValidity);
            writer.Text("use", box.Use);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private Task ListMessagesAsync(StoreArgumentValues values, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var afterUid = (uint)Math.Clamp(values.Integer("after_uid") ?? 0, 0, uint.MaxValue);
        var limit = (int)Math.Clamp(values.Integer("limit") ?? DefaultPageLimit, int.MinValue, int.MaxValue);
        var page = Found(ListMessages(values.Text("owner")!, values.Text("mailbox")!, afterUid, limit));
        writer.BeginList("messages");
        foreach (var message in page.Messages)
        {
            writer.BeginItem();
            WriteSummary(writer, message);
            writer.EndItem();
        }

        writer.EndList();
        writer.Flag("has_more", page.HasMore);
        return Task.CompletedTask;
    }

    private Task ReadMessageAsync(StoreArgumentValues values, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var uid = (uint)Math.Clamp(values.Integer("uid")!.Value, 0, uint.MaxValue);
        var message = Found(ReadMessage(values.Text("owner")!, values.Text("mailbox")!, uid));
        WriteSummary(writer, message.Summary);
        writer.Bytes("bytes", message.Bytes);
        return Task.CompletedTask;
    }
}
