using System.Globalization;
using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The mail store's own registration (ADR-0200, BL-2480): its operations by name give the same results, events and
/// refusals as the typed members of <see cref="ComposedStores"/>, which forward to it. No network.
/// </summary>
[TestClass]
public sealed class MailStoreOperationsTests
{
    private const string First = "Subject: one\r\n\r\nfirst\r\n";
    private const string Second = "Subject: two\r\n\r\nsecond body\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_TheMailStore_NamesItsFourOperations()
    {
        await using var serving = Create();

        var mail = serving.Stores.DescribeStores().Single(description => description.Store == StoreName.Mail);

        CollectionAssert.AreEqual(new[] { "deliver", "list_mailboxes", "list_messages", "read_message" }, mail.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.List, StoreOperationKind.Read },
            mail.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task Deliver_ByName_GivesTheTypedMembersResultAndTheSameSeededEvent()
    {
        await using var typed = Create();
        await using var named = Create();
        await using var typedEvents = typed.Events.Subscribe(new SurlEventSubscriptionOptions());
        await using var namedEvents = named.Events.Subscribe(new SurlEventSubscriptionOptions());

        var expected = await typed.Stores.SeedMailAsync("b@y", Bytes(First), TestContext.CancellationToken);
        var writer = await RunAsync(named, "deliver", Recipient("b@y"), ("message", StoreArgumentValue.Bytes(Bytes(First))));

        CollectionAssert.AreEqual(new[] { "recipient=deliverable", "delivery=succeeded" }, writer.Lines);
        Assert.AreEqual(MailRecipientLookup.Deliverable, expected.Recipient);
        Assert.IsTrue(typedEvents.TryRead(out var typedEvent));
        Assert.IsTrue(namedEvents.TryRead(out var namedEvent));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)namedEvent!).Change);
        Assert.AreEqual(((StoreChangedEvent)typedEvent!).Account, ((StoreChangedEvent)namedEvent).Account);
        Assert.AreEqual(Read(typed, "b", "INBOX").Lines.Count, Read(named, "b", "INBOX").Lines.Count);
    }

    [TestMethod]
    public async Task Deliver_AnUnknownRecipientAndATooLargeMessage_GiveTheTypedMembersResults()
    {
        await using var serving = Create(allowAnonymous: false, accounts: [new Account("alice", "secret")], maxUploadBytes: 8);
        var unknownTyped = await serving.Stores.SeedMailAsync("bob@example.com", Bytes("x"), TestContext.CancellationToken);
        var tooLargeTyped = await serving.Stores.SeedMailAsync("alice@example.com", Bytes(First), TestContext.CancellationToken);

        var unknown = await RunAsync(serving, "deliver", Recipient("bob@example.com"), ("message", StoreArgumentValue.Bytes(Bytes("x"))));
        var tooLarge = await RunAsync(serving, "deliver", Recipient("alice@example.com"), ("message", StoreArgumentValue.Bytes(Bytes(First))));
        var invalid = await RunAsync(serving, "deliver", Recipient("<<>>"), ("message", StoreArgumentValue.Bytes(Bytes("x"))));

        Assert.AreEqual(MailRecipientLookup.NoSuchAccount, unknownTyped.Recipient);
        Assert.AreEqual(MailStoreOutcome.MessageTooLarge, tooLargeTyped.Delivery);
        CollectionAssert.AreEqual(new[] { "recipient=no_such_account", "delivery=" }, unknown.Lines);
        CollectionAssert.AreEqual(new[] { "recipient=deliverable", "delivery=message_too_large" }, tooLarge.Lines);
        CollectionAssert.AreEqual(new[] { "recipient=invalid_address", "delivery=" }, invalid.Lines);
    }

    [TestMethod]
    public async Task ListMailboxesAndListMessages_ByName_GiveTheTypedMembersResults()
    {
        await using var serving = Create();
        await serving.Stores.SeedMailAsync("b@y", Bytes(First), TestContext.CancellationToken);
        await serving.Stores.SeedMailAsync("b@y", Bytes(Second), TestContext.CancellationToken);
        var box = serving.Stores.ListMailboxes("b").Value![0];
        var page = serving.Stores.ListMessages("b", "inbox", 0, 1).Value!;
        var rest = serving.Stores.ListMessages("b", "inbox", page.Messages[0].Uid).Value!;

        var boxes = await RunAsync(serving, "list_mailboxes", Owner("b"));
        var first = await RunAsync(serving, "list_messages", Owner("b"), ("mailbox", StoreArgumentValue.Text("inbox")), ("limit", StoreArgumentValue.Integer(1)));
        var after = await RunAsync(serving, "list_messages", Owner("b"), ("mailbox", StoreArgumentValue.Text("inbox")), ("after_uid", StoreArgumentValue.Integer(page.Messages[0].Uid)));

        CollectionAssert.AreEqual(
            new[]
            {
                "list mailboxes", "item", $"name={box.Name}", $"message_count={box.MessageCount}", $"unseen_count={box.UnseenCount}",
                $"uid_validity={box.UidValidity}", "use=", "end item", "end list",
            },
            boxes.Lines);
        CollectionAssert.AreEqual(MessageLines(page), first.Lines);
        CollectionAssert.AreEqual(MessageLines(rest), after.Lines);
        Assert.IsTrue(page.HasMore);
        Assert.IsFalse(rest.HasMore);
    }

    [TestMethod]
    public async Task ReadMessage_ByName_GivesTheTypedMembersSummaryAndExactBytes()
    {
        await using var serving = Create();
        await serving.Stores.SeedMailAsync("b@y", Bytes(First), TestContext.CancellationToken);
        var typed = serving.Stores.ReadMessage("b", "INBOX", serving.Stores.ListMessages("b", "INBOX").Value!.Messages[0].Uid).Value!;

        var read = await RunAsync(
            serving, "read_message", Owner("b"), ("mailbox", StoreArgumentValue.Text("INBOX")), ("uid", StoreArgumentValue.Integer(typed.Summary.Uid)));

        CollectionAssert.AreEqual(
            new[]
            {
                $"uid={typed.Summary.Uid}", $"size={typed.Summary.Size}", $"flags={(long)typed.Summary.Flags}",
                $"internal_date={typed.Summary.InternalDate.ToString("O", CultureInfo.InvariantCulture)}", $"bytes={Convert.ToBase64String(typed.Bytes.Span)}",
            },
            read.Lines);
        Assert.AreEqual(First, Encoding.ASCII.GetString(typed.Bytes.Span));
    }

    [TestMethod]
    public async Task Reads_ByName_RefuseWhatTheTypedMembersDoNotFindOrRefuse_WithTheirReason()
    {
        await using var serving = Create();
        await serving.Stores.SeedMailAsync("b@y", Bytes(First), TestContext.CancellationToken);
        var inbox = ("mailbox", StoreArgumentValue.Text("INBOX"));

        await using var accounts = Create(allowAnonymous: false, accounts: [new Account("alice", "secret")]);
        var noBoxes = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(accounts, "list_mailboxes", Owner("nobody")));
        var noMailbox = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(serving, "list_messages", Owner("b"), ("mailbox", StoreArgumentValue.Text("Nope"))));
        var badLimit = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "list_messages", Owner("b"), inbox, ("limit", StoreArgumentValue.Integer(5000))));
        var noMessage = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "read_message", Owner("b"), inbox, ("uid", StoreArgumentValue.Integer(-3))));

        Assert.AreEqual(accounts.Stores.ListMailboxes("nobody").Reason, noBoxes.Message);
        Assert.AreEqual(serving.Stores.ListMessages("b", "Nope").Reason, noMailbox.Message);
        Assert.AreEqual(serving.Stores.ListMessages("b", "INBOX", 0, 5000).Reason, badLimit.Message);
        Assert.AreEqual(serving.Stores.ReadMessage("b", "INBOX", 0).Reason, noMessage.Message);
    }

    [TestMethod]
    public async Task Operations_ABadArgument_IsRefusedBeforeAnythingChanges()
    {
        await using var serving = Create();

        await Assert.ThrowsExactlyAsync<StoreArgumentException>(() => RunAsync(serving, "deliver", Recipient("b@y")));
        Assert.AreEqual(0, serving.Stores.ListMailboxes("b").Value![0].MessageCount);
    }

    [TestMethod]
    public async Task Seed_WithACancelledToken_ARestartOverTheFilesHoldsTheMessage()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var files = new MailStoreFiles(fileSystem, Path.Join(InMemoryContentFileSystem.RootPath, ".surl", "mail"));
        await using var serving = Create();
        var mail = await MailboxStore.LoadAsync(files, [], true, TimeProvider.System, cancellationToken: TestContext.CancellationToken);
        var registration = new MailStoreRegistration(mail, new MailOwnerAgreement(serving.Stores.Accounts, mail));

        var seeded = await registration.SeedAsync("b@y", Bytes(First), new CancellationToken(canceled: true));

        Assert.AreEqual(MailStoreOutcome.Succeeded, seeded.Delivery);
        var reloaded = await MailboxStore.LoadAsync(files, [], true, TimeProvider.System, cancellationToken: TestContext.CancellationToken);
        Assert.AreEqual(MailStoreOutcome.Succeeded, reloaded.ReadMailbox(reloaded.ViewFor(null), "INBOX", out var inbox));
        Assert.HasCount(1, inbox!.Messages);
    }

    [TestMethod]
    public async Task TheRegistration_DeclaresItsPlaceAndDoesNothingOnLoadOrSave()
    {
        await using var serving = Create();
        var registration = new MailStoreRegistration(serving.Stores.Mail, new MailOwnerAgreement(serving.Stores.Accounts, serving.Stores.Mail));

        Assert.AreEqual(StoreName.Mail, registration.Name);
        CollectionAssert.AreEqual(BuiltInStoreOrder.Before(registration.Name).ToArray(), registration.Dependencies.ToArray());
        CollectionAssert.AreEqual(new[] { StoreName.Bus }, registration.LoadsAfter.ToArray());
        Assert.AreEqual(StoreName.Accounts, registration.Agreements.Single().Partner);
        Assert.IsNull(registration.FolderName);
        Assert.IsFalse(registration.DeliveredToEnabled);
        await registration.LoadAsync(null!, TestContext.CancellationToken);
        await registration.SaveAsync(null!, TestContext.CancellationToken);
        await registration.Agreements.Single().AgreeAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task TheRegistration_ResetAndASnapshotsRestore_ReturnTheMailStoreToWhatItWas()
    {
        await using var serving = Create();
        var registration = new MailStoreRegistration(serving.Stores.Mail, new MailOwnerAgreement(serving.Stores.Accounts, serving.Stores.Mail));
        await serving.Stores.SeedMailAsync("b@y", Bytes(First), TestContext.CancellationToken);

        var snapshot = await registration.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        await registration.ResetAsync(TestContext.CancellationToken);
        Assert.AreEqual(0, serving.Stores.ListMailboxes("b").Value![0].MessageCount);
        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(1, serving.Stores.ListMailboxes("b").Value![0].MessageCount);
    }

    private static ReadOnlyMemory<byte> Bytes(string text) => Encoding.ASCII.GetBytes(text);

    private static (string, StoreArgumentValue) Recipient(string recipient) => ("recipient", StoreArgumentValue.Text(recipient));

    private static (string, StoreArgumentValue) Owner(string owner) => ("owner", StoreArgumentValue.Text(owner));

    private static List<string> MessageLines(ComposedMailMessagePage page)
    {
        List<string> lines = ["list messages"];
        foreach (var message in page.Messages)
        {
            lines.AddRange(["item", $"uid={message.Uid}", $"size={message.Size}", $"flags={(long)message.Flags}", $"internal_date={message.InternalDate.ToString("O", CultureInfo.InvariantCulture)}", "end item"]);
        }

        lines.Add("end list");
        lines.Add($"has_more={page.HasMore}");
        return lines;
    }

    private Task<RecordingWriter> RunAsync(TestStoreInstance serving, string operation, params (string Name, StoreArgumentValue Value)[] arguments) =>
        RunCoreAsync(serving, operation, arguments);

    private async Task<RecordingWriter> RunCoreAsync(TestStoreInstance serving, string operation, (string Name, StoreArgumentValue Value)[] arguments)
    {
        var writer = new RecordingWriter();
        await serving.Stores.RunOperationAsync(
            StoreName.Mail,
            operation,
            arguments.ToDictionary(argument => argument.Name, argument => argument.Value),
            writer,
            TestContext.CancellationToken);
        return writer;
    }

    private RecordingWriter Read(TestStoreInstance serving, string owner, string mailbox)
    {
        var writer = new RecordingWriter();
        var page = serving.Stores.ListMessages(owner, mailbox).Value!;
        foreach (var message in page.Messages)
        {
            writer.Number("uid", message.Uid);
        }

        return writer;
    }

    private static TestStoreInstance Create(bool allowAnonymous = true, IReadOnlyList<Account>? accounts = null, long? maxUploadBytes = null) =>
        TestStoreInstance.Create(
            allowAnonymous: allowAnonymous,
            accounts: accounts,
            maxUploadBytes: maxUploadBytes ?? ExchangeLimits.Default.MaxUploadBytes);

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public List<string> Lines { get; } = [];

        public void Text(string name, string? value) => Lines.Add($"{name}={value}");

        public void Number(string name, long value) => Lines.Add($"{name}={value}");

        public void Flag(string name, bool value) => Lines.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Lines.Add($"{name}={Convert.ToBase64String(value.Span)}");

        public void BeginList(string name) => Lines.Add($"list {name.Replace('_', ' ')}");

        public void BeginItem() => Lines.Add("item");

        public void EndItem() => Lines.Add("end item");

        public void EndList() => Lines.Add("end list");
    }
}
