using System.Net;
using System.Text;
using Surl.Content;
using Surl.Control;
using Surl.Core;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The control endpoint's target over a composed instance (ADR-0124 decision 7, BL-816): each request reaches the
/// instance's fault plan or stores, and each refusal is the <see cref="ControlRefusalKind"/> the ADR's error table
/// names. No network: the instances are composed and never served.
/// </summary>
[TestClass]
public sealed class ComposedControlTargetTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AddFault_AnItem_AddsTheRuleUnderTheNextIdAndListFaultsWritesItBack()
    {
        await using var serving = await ComposeAsync("--fault", "refuse-login;account=alice");
        var target = TargetOf(serving);

        var faultId = target.AddFault("error;scheme=smtp;reply=550 no%3B really;times=2");

        Assert.AreEqual("f2", faultId);
        CollectionAssert.AreEqual(
            new[]
            {
                new ControlFault("f1", "refuse-login;account=alice", null),
                new ControlFault("f2", "error;scheme=smtp;reply=550 no%3B really;times=2", 2),
            },
            target.ListFaults().ToArray());
    }

    [TestMethod]
    public async Task AddFault_AnItemTheReaderRefuses_IsABadRequestWithTheReadersText()
    {
        await using var serving = await ComposeAsync();

        var refusal = Assert.ThrowsExactly<ControlRefusalException>(() => TargetOf(serving).AddFault("nosuch"));

        Assert.AreEqual(ControlRefusalKind.BadRequest, refusal.Kind);
        StringAssert.Contains(refusal.Message, "option --fault: unknown kind nosuch");
        Assert.IsEmpty(serving.Faults.Rules);
    }

    [TestMethod]
    public async Task AddFault_APlanAlreadyFull_IsAConflict()
    {
        await using var serving = await ComposeAsync();
        for (var count = 0; count < FaultPlan.MaxRules; count++)
        {
            serving.Faults.Add(new FaultRule(string.Empty, FaultKind.RefuseLogin));
        }

        var refusal = Assert.ThrowsExactly<ControlRefusalException>(() => TargetOf(serving).AddFault("drop"));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
    }

    [TestMethod]
    public async Task RemoveFault_AKnownAndAnUnknownId_RemovesTheRuleAndReportsWhichWasThere()
    {
        await using var serving = await ComposeAsync("--fault", "drop");
        var target = TargetOf(serving);

        Assert.IsTrue(target.RemoveFault("f1"));
        Assert.IsFalse(target.RemoveFault("f1"));
        Assert.IsEmpty(target.ListFaults());
    }

    [TestMethod]
    public async Task SeedMailAsync_ADeliverableRecipient_DeliversTheMessage()
    {
        await using var serving = await ComposeAsync("--allow-anonymous");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await TargetOf(serving).SeedMailAsync("b@y", "Subject: s\r\n\r\nbody\r\n"u8.ToArray(), TestContext.CancellationToken);

        Assert.IsTrue(subscription.TryRead(out var seeded));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)seeded!).Change);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task WritesDeliveredTo_FollowsTheMailDeliveredToOption(bool on)
    {
        await using var serving = await ComposeAsync(on ? ["-u", "alice:secret", "--mail-delivered-to"] : ["-u", "alice:secret"]);

        Assert.AreEqual(on, TargetOf(serving).WritesDeliveredTo);
    }

    [TestMethod]
    [DataRow(false, "Subject: hi\r\n\r\nbody\r\n")]
    [DataRow(true, "Delivered-To: alice@example.com\r\nSubject: hi\r\n\r\nbody\r\n")]
    public async Task PostMail_ThroughTheEndpoint_StoresDeliveredToFirstOnlyWhenOn(bool on, string expected)
    {
        await using var serving = await ComposeAsync(on ? ["-u", "alice:secret", "--mail-delivered-to"] : ["-u", "alice:secret"]);
        const string token = "0123456789abcdefghijklmnopqrstuv";
        var endpoint = new ControlEndpoint(TargetOf(serving), new ControlToken(token));
        const string body = "Subject: hi\r\n\r\nbody\r\n";
        var request = $"POST /v1/mail?to=alice%40example.com HTTP/1.1\r\nHost: 127.0.0.1\r\nAuthorization: Bearer {token}\r\nConnection: close\r\nContent-Type: message/rfc822\r\nContent-Length: {body.Length}\r\n\r\n{body}";
        var peer = new IPEndPoint(IPAddress.Loopback, 50000);
        var connection = new InMemoryConnection([Encoding.UTF8.GetBytes(request)], remoteEndPoint: peer);
        var context = new ExchangeContext(
            1, new ListenUrl("http", "127.0.0.1", 0).WithBoundPort(18999), new IPEndPoint(IPAddress.Loopback, 18999), peer,
            new RecordingExchangeLog(), TimeProvider.System, TestContext.CancellationToken);

        await endpoint.ServeAsync(connection, context);

        StringAssert.StartsWith(Encoding.UTF8.GetString(connection.WrittenBytes), "HTTP/1.1 204");
        var target = TargetOf(serving);
        var page = await target.ListMessagesAsync("alice", "INBOX", 0, 10, TestContext.CancellationToken);
        var stored = await target.ReadMessageAsync("alice", "INBOX", page.Messages.Single().Uid, TestContext.CancellationToken);
        Assert.AreEqual(expected, Encoding.UTF8.GetString(stored.Bytes.Span));
    }

    [TestMethod]
    public async Task SeedMailAsync_AnInvalidAddressNoSuchAccountOrATooLargeMessage_IsRefusedByKind()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret", "--max-filesize", "8");
        var target = TargetOf(serving);

        var invalid = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SeedMailAsync("<<>>", "x"u8.ToArray(), TestContext.CancellationToken));
        var unknown = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SeedMailAsync("bob@example.com", "x"u8.ToArray(), TestContext.CancellationToken));
        var tooLarge = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SeedMailAsync("alice@example.com", "Subject: far too long\r\n\r\n"u8.ToArray(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.BadRequest, invalid.Kind);
        Assert.AreEqual(ControlRefusalKind.NotFound, unknown.Kind);
        Assert.AreEqual("no mailbox receives mail for bob@example.com", unknown.Message);
        Assert.AreEqual(ControlRefusalKind.Conflict, tooLarge.Kind);
        Assert.AreEqual("the mail store did not deliver to alice@example.com: MessageTooLarge", tooLarge.Message);
    }

    [TestMethod]
    public async Task SeedMailAsync_ARecipientOutsideTheMailDomains_IsNotFound()
    {
        await using var serving = await ComposeAsync("--mail-domain", "example.com", "-u", "alice:secret");

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => TargetOf(serving).SeedMailAsync("bob@elsewhere.org", "x"u8.ToArray(), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.NotFound, refusal.Kind);
        Assert.AreEqual("no mailbox receives mail for bob@elsewhere.org", refusal.Message);
    }

    [TestMethod]
    public async Task ReadEventsAsync_AnAccountAddedThenCancelled_YieldsItsStoreChangeAndItsMailboxThenEnds()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await using var events = target.ReadEventsAsync(cancellation.Token).GetAsyncEnumerator(TestContext.CancellationToken);
        var moved = events.MoveNextAsync();

        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);
        var yielded = await moved;
        var current = events.Current;
        var yieldedMailbox = await events.MoveNextAsync();
        var mailbox = (StoreChangedEvent)events.Current;
        var movedAfterCancel = events.MoveNextAsync();
        await cancellation.CancelAsync();

        Assert.IsTrue(yielded);
        Assert.AreEqual(StoreKind.Accounts, ((StoreChangedEvent)current).Store);
        Assert.IsTrue(yieldedMailbox);
        Assert.AreEqual(StoreKind.Mail, mailbox.Store);
        Assert.AreEqual(StoreChange.Created, mailbox.Change);
        Assert.IsFalse(await movedAfterCancel);
    }

    [TestMethod]
    public async Task ReadEventsAsync_Cancelled_EndsTheReadWithoutThrowing()
    {
        await using var serving = await ComposeAsync();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await using var events = TargetOf(serving).ReadEventsAsync(cancellation.Token).GetAsyncEnumerator(TestContext.CancellationToken);
        var moved = events.MoveNextAsync();

        await cancellation.CancelAsync();

        Assert.IsFalse(await moved);
    }

    [TestMethod]
    public async Task WriteFileAsyncAndDeleteFileAsync_AFile_WriteItThenDeleteIt()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);

        await target.WriteFileAsync("/a/b.txt", "bytes"u8.ToArray(), TestContext.CancellationToken);
        var kindAfterWrite = serving.Stores.Content.GetEntryKind(serving.Stores.Content.MapRequestPath("/a/b.txt"));
        var deleted = await target.DeleteFileAsync("/a/b.txt", TestContext.CancellationToken);
        var deletedAgain = await target.DeleteFileAsync("/a/b.txt", TestContext.CancellationToken);

        Assert.AreEqual(ContentEntryKind.File, kindAfterWrite);
        Assert.IsTrue(deleted);
        Assert.IsFalse(deletedAgain);
    }

    [TestMethod]
    public async Task SetFileReadOnlyAsync_ASeededFile_IsMarkedThenMadeWritable()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);
        var location = serving.Stores.Content.MapRequestPath("/a/b.txt");
        await target.WriteFileAsync("/a/b.txt", "bytes"u8.ToArray(), TestContext.CancellationToken);

        var marked = await target.SetFileReadOnlyAsync("/a/b.txt", true, TestContext.CancellationToken);
        var readOnlyAfterMark = serving.Stores.Content.GetFileStatus(location)!.IsReadOnly;
        var unmarked = await target.SetFileReadOnlyAsync("/a/b.txt", false, TestContext.CancellationToken);
        var readOnlyAfterUnmark = serving.Stores.Content.GetFileStatus(location)!.IsReadOnly;
        var absent = await target.SetFileReadOnlyAsync("/a/missing.txt", true, TestContext.CancellationToken);
        var badPath = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SetFileReadOnlyAsync("/../x", true, TestContext.CancellationToken));

        Assert.IsTrue(marked);
        Assert.IsTrue(readOnlyAfterMark);
        Assert.IsTrue(unmarked);
        Assert.IsFalse(readOnlyAfterUnmark);
        Assert.IsFalse(absent);
        Assert.AreEqual("/../x is not a path a request may name", badPath.Message);
    }

    [TestMethod]
    public async Task CreateLinkAsync_PeerLinksOn_MakesALinkThatReadLinkAsyncReads()
    {
        await using var serving = await ComposeAsync("--allow-peer-links");
        var target = TargetOf(serving);

        await target.CreateLinkAsync("/l", "/a.txt", TestContext.CancellationToken);
        var read = await target.ReadLinkAsync("/l", TestContext.CancellationToken);

        Assert.AreEqual("/a.txt", read);
    }

    [TestMethod]
    [DataRow("/l", "/a.txt", ControlRefusalKind.Conflict, "something is already at /l")]
    [DataRow("/no/l", "/a.txt", ControlRefusalKind.NotFound, "no folder holds /no/l")]
    [DataRow("/.hidden", "/a.txt", ControlRefusalKind.BadRequest, "the content store does not permit a link at /.hidden")]
    [DataRow("/m", "/../x", ControlRefusalKind.BadRequest, "a link may not have the target given for /m")]
    [DataRow("/../x", "/a.txt", ControlRefusalKind.BadRequest, "/../x is not a path a request may name")]
    public async Task CreateLinkAsync_ARefusedLink_IsRefusedByKind(string path, string linkTarget, ControlRefusalKind kind, string message)
    {
        await using var serving = await ComposeAsync("--allow-peer-links");
        var target = TargetOf(serving);
        await target.CreateLinkAsync("/l", "/a.txt", TestContext.CancellationToken);

        var refused = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.CreateLinkAsync(path, linkTarget, TestContext.CancellationToken));

        Assert.AreEqual(kind, refused.Kind);
        Assert.AreEqual(message, refused.Message);
    }

    [TestMethod]
    public void RefusalOfALink_AResultWithNoTextOfItsOwn_IsABadRequestThatNothingIsPermitted()
    {
        var refusal = ComposedControlTarget.RefusalOfALink((ContentLinkResult)99, "/l");

        Assert.AreEqual(ControlRefusalKind.BadRequest, refusal.Kind);
        Assert.AreEqual("the content store does not permit a link at /l", refusal.Message);
    }
    [TestMethod]
    public async Task CreateLinkAsync_PeerLinksOff_IsAConflictAndMakesNothing()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);

        var refused = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.CreateLinkAsync("/l", "/a.txt", TestContext.CancellationToken));
        var absent = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.ReadLinkAsync("/l", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refused.Kind);
        Assert.AreEqual("peer links are off (--allow-peer-links), so none was made at /l", refused.Message);
        Assert.AreEqual(ControlRefusalKind.NotFound, absent.Kind);
        Assert.AreEqual("no link at /l", absent.Message);
    }

    [TestMethod]
    public async Task CreateLinkAsync_OneLinkPastTheBound_IsAConflict()
    {
        await using var serving = await ComposeAsync("--allow-peer-links");
        for (var index = 0; index < ContentStore.MaxPeerLinks; index++)
        {
            await serving.Stores.CreateFileLinkAsync("/l" + index, "/a.txt");
        }

        var refused = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => TargetOf(serving).CreateLinkAsync("/last", "/a.txt", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refused.Kind);
        Assert.AreEqual("the content store keeps no more links, so none was made at /last", refused.Message);
    }
    [TestMethod]
    public async Task SetFileOwnerAsync_ASeededFile_ListsTheOwnerAndAMissingPathIsFalse()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);
        await target.WriteFileAsync("/a/b.txt", "bytes"u8.ToArray(), TestContext.CancellationToken);

        var set = await target.SetFileOwnerAsync("/a/b.txt", 1000, 2000, TestContext.CancellationToken);
        var entry = serving.Stores.ListFolder("/a", null, 10, TestContext.CancellationToken).Value!.Entries.Single();
        var absent = await target.SetFileOwnerAsync("/a/missing.txt", 1, 1, TestContext.CancellationToken);
        var badPath = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SetFileOwnerAsync("/../x", 1, 1, TestContext.CancellationToken));

        Assert.IsTrue(set);
        Assert.AreEqual(1000u, entry.OwnerId);
        Assert.AreEqual(2000u, entry.GroupId);
        Assert.IsFalse(absent);
        Assert.AreEqual("/../x is not a path a request may name", badPath.Message);
    }

    [TestMethod]
    public async Task SetFileOwnerAsync_OneEntryPastTheOwnerRecordBound_IsAConflict()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);
        for (var index = 0; index <= ContentStore.MaxOwnerRecords; index++)
        {
            serving.Stores.SeedFolder("/d" + index);
        }

        for (var index = 0; index < ContentStore.MaxOwnerRecords; index++)
        {
            await serving.Stores.SetFileOwnerAsync("/d" + index, 1, 1);
        }

        var refused = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.SetFileOwnerAsync("/d" + ContentStore.MaxOwnerRecords, 1, 1, TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refused.Kind);
        Assert.AreEqual($"the content store records no more owners, so none was set at /d{ContentStore.MaxOwnerRecords}", refused.Message);
    }

    [TestMethod]
    public async Task WriteFileAsync_ANotPermittedPathATooLargeFileOrABadPath_IsRefusedByKind()
    {
        await using var serving = await ComposeAsync("--max-filesize", "2");
        var target = TargetOf(serving);

        var notPermitted = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.WriteFileAsync("/.surl/x", "x"u8.ToArray(), TestContext.CancellationToken));
        var tooLarge = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.WriteFileAsync("/big.txt", "too big"u8.ToArray(), TestContext.CancellationToken));
        var badPath = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.WriteFileAsync("/../x", "x"u8.ToArray(), TestContext.CancellationToken));
        var badDeletePath = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.DeleteFileAsync("/../x", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.BadRequest, notPermitted.Kind);
        Assert.AreEqual(ControlRefusalKind.Conflict, tooLarge.Kind);
        Assert.AreEqual(ControlRefusalKind.BadRequest, badPath.Kind);
        Assert.AreEqual("/../x is not a path a request may name", badDeletePath.Message);
    }

    [TestMethod]
    public async Task PublishMessageAsync_ATopic_PublishesItRetained()
    {
        await using var serving = await ComposeAsync();
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await TargetOf(serving).PublishMessageAsync(new ControlMessage("t/1", null, "hi"u8.ToArray(), true), TestContext.CancellationToken);

        using var reader = serving.Stores.Bus.Connect();
        var retained = reader.Subscribe("#", _ => { }, includeRetained: true).RetainedMessages;
        Assert.AreEqual("t/1", retained.Single().Topic);
    }

    [TestMethod]
    public async Task PublishMessageAsync_AnUnknownQueueOrAnInvalidTopic_IsRefusedByKind()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);

        var unknownQueue = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.PublishMessageAsync(new ControlMessage(null, "nosuch", "x"u8.ToArray(), false), TestContext.CancellationToken));
        var invalidTopic = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.PublishMessageAsync(new ControlMessage("a/#", null, "x"u8.ToArray(), false), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.NotFound, unknownQueue.Kind);
        Assert.AreEqual("the message bus refused the message: UnknownQueue", unknownQueue.Message);
        Assert.AreEqual(ControlRefusalKind.BadRequest, invalidTopic.Kind);
    }

    [TestMethod]
    [DataRow(MessageBusOutcome.UnknownQueue, ControlRefusalKind.NotFound)]
    [DataRow(MessageBusOutcome.InvalidTopic, ControlRefusalKind.BadRequest)]
    [DataRow(MessageBusOutcome.InvalidQueueName, ControlRefusalKind.BadRequest)]
    [DataRow(MessageBusOutcome.MessageTooLarge, ControlRefusalKind.BadRequest)]
    [DataRow(MessageBusOutcome.QueueFull, ControlRefusalKind.Conflict)]
    [DataRow(MessageBusOutcome.StoreFull, ControlRefusalKind.Conflict)]
    [DataRow(MessageBusOutcome.InvalidFilter, ControlRefusalKind.Conflict)]
    [DataRow(MessageBusOutcome.TooManyTopics, ControlRefusalKind.Conflict)]
    public void RefusalKindOf_EachOutcome_IsTheKindItsStatusNames(MessageBusOutcome outcome, ControlRefusalKind expected)
    {
        Assert.AreEqual(expected, ComposedControlTarget.RefusalKindOf(outcome));
    }

    [TestMethod]
    public async Task AddAccountAsyncAndRemoveAccountAsync_AnAccount_AddAndRemoveIt()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);

        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "alice", "bob" }, serving.Stores.Accounts.UserNames.ToArray());
        Assert.IsTrue(await target.RemoveAccountAsync("bob", TestContext.CancellationToken));
        Assert.IsFalse(await target.RemoveAccountAsync("bob", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task AddAccountAsync_ANameThatHasAnAccount_IsAConflictAndKeepsTheAccount()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddAccountAsync("alice", "changed", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.AreEqual("user alice already has an account", refusal.Message);
        CollectionAssert.AreEqual(new[] { "alice" }, serving.Stores.Accounts.UserNames.ToArray());
        Assert.IsTrue(serving.Stores.Accounts.CheckPassword("alice", "secret"u8));
    }

    [TestMethod]
    public async Task AddAccountAsync_ASecondBearerTokenAccount_IsAConflictThatNamesItAndKeepsTheFirst()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);
        await target.AddAccountAsync("", "first", TestContext.CancellationToken);

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddAccountAsync("", "second", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.AreEqual("the Bearer-token account already exists", refusal.Message);
        CollectionAssert.AreEqual(new[] { "alice", "" }, serving.Stores.Accounts.UserNames.ToArray());
        Assert.IsTrue(serving.Stores.Accounts.CheckBearerToken("first"u8));
    }

    [TestMethod]
    public async Task SetAccountPasswordAsync_KnownAndUnknownUserAndEmptyPassword_ChangesAnswersAndRefuses()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);

        var known = await target.SetAccountPasswordAsync("alice", "changed", TestContext.CancellationToken);
        var unknown = await target.SetAccountPasswordAsync("nobody", "changed", TestContext.CancellationToken);
        var empty = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.SetAccountPasswordAsync("alice", "", TestContext.CancellationToken));

        Assert.IsTrue(known);
        Assert.IsFalse(unknown);
        Assert.AreEqual(ControlRefusalKind.BadRequest, empty.Kind);
        Assert.IsTrue(serving.Stores.Accounts.CheckPassword("alice", "changed"u8));
        Assert.IsFalse(serving.Stores.Accounts.CheckPassword("alice", "secret"u8));
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_InMemory_RestoreTheFileTheSnapshotHeld()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);
        await target.WriteFileAsync("/kept.txt", "kept"u8.ToArray(), TestContext.CancellationToken);

        var snapshot = await target.SnapshotAsync(null, TestContext.CancellationToken);
        await target.ResetAsync(null, TestContext.CancellationToken);
        var kindAfterReset = FileKind(serving, "/kept.txt");
        await target.RestoreAsync(snapshot, null, TestContext.CancellationToken);

        Assert.AreEqual(ContentEntryKind.None, kindAfterReset);
        Assert.AreEqual(ContentEntryKind.File, FileKind(serving, "/kept.txt"));
    }

    [TestMethod]
    public async Task ResetAndSnapshotAsync_StoresOnDisk_AreConflicts()
    {
        await using var serving = await ComposeAsync("--directory", "served");
        var target = TargetOf(serving);

        var reset = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.ResetAsync(null, TestContext.CancellationToken));
        var snapshot = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.SnapshotAsync(null, TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, reset.Kind);
        Assert.AreEqual(ControlRefusalKind.Conflict, snapshot.Kind);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_NamedStores_ChangeOnlyThose()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);
        await target.WriteFileAsync("/kept.txt", "kept"u8.ToArray(), TestContext.CancellationToken);
        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);

        var snapshot = await target.SnapshotAsync([StoreKind.Content, StoreKind.Accounts], TestContext.CancellationToken);
        await target.ResetAsync([StoreKind.Accounts], TestContext.CancellationToken);
        var usersAfterReset = serving.Stores.Accounts.UserNames.ToArray();
        await target.ResetAsync([StoreKind.Content], TestContext.CancellationToken);
        await target.RestoreAsync(snapshot, [StoreKind.Accounts], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "alice" }, usersAfterReset);
        CollectionAssert.AreEqual(new[] { "alice", "bob" }, serving.Stores.Accounts.UserNames.ToArray());
        Assert.AreEqual(ContentEntryKind.None, FileKind(serving, "/kept.txt"));
    }

    [TestMethod]
    public async Task ResetAsync_AccountsOnADataDirectory_ReturnsTheAccountsToThoseAtStart()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "-u", "alice:secret", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { DataDirectoryFileSystem = disk },
            TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        var target = TargetOf(serving);
        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);

        await target.ResetAsync([StoreKind.Accounts], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "alice" }, serving.Stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_AStoreNotHeld_AreConflictsAndChangeNothing()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);
        var snapshot = await target.SnapshotAsync(null, TestContext.CancellationToken);
        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);
        StoreName[] named = [StoreKind.Accounts, StoreKind.Keyspace];

        var refusals = new[]
        {
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.ResetAsync(named, TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.SnapshotAsync(named, TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.RestoreAsync(snapshot, named, TestContext.CancellationToken)),
        };

        foreach (var refusal in refusals)
        {
            Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
            Assert.AreEqual("Keyspace: This instance does not hold this store.", refusal.Message);
        }

        CollectionAssert.AreEqual(new[] { "alice", "bob" }, serving.Stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task RestoreAsync_AStoreNotInTheSnapshot_IsAConflictAndChangesNothing()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var target = TargetOf(serving);
        var snapshot = await target.SnapshotAsync([StoreKind.Content], TestContext.CancellationToken);
        await target.AddAccountAsync("bob", "builder", TestContext.CancellationToken);

        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RestoreAsync(snapshot, [StoreKind.Content, StoreKind.Accounts], TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, refusal.Kind);
        Assert.AreEqual("Accounts: The snapshot does not hold this store.", refusal.Message);
        CollectionAssert.AreEqual(new[] { "alice", "bob" }, serving.Stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task ProxyAndTlsSrpAccounts_AddRefuseADuplicateSetPasswordAndRemove_ChangeTheirOwnStores()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(["-U", "pat:pw", "--tlsuser", "jsmith", "--tlspassword", "abc", "--allow-anonymous", "https://127.0.0.1:0/"]), new StartTestSeams().Seams, TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        var target = TargetOf(serving);

        await target.AddProxyAccountAsync("bob", "builder", TestContext.CancellationToken);
        var proxyTwice = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddProxyAccountAsync("bob", "changed", TestContext.CancellationToken));
        await target.AddTlsSrpAccountAsync("carol", "pw", TestContext.CancellationToken);
        var srpTwice = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddTlsSrpAccountAsync("carol", "pw2", TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.Conflict, proxyTwice.Kind);
        Assert.AreEqual("user bob already has a proxy account", proxyTwice.Message);
        Assert.AreEqual(ControlRefusalKind.Conflict, srpTwice.Kind);
        Assert.AreEqual("user carol already has a TLS-SRP account", srpTwice.Message);
        Assert.IsTrue(await target.SetProxyAccountPasswordAsync("bob", "rotated", TestContext.CancellationToken));
        Assert.IsFalse(await target.SetProxyAccountPasswordAsync("eve", "rotated", TestContext.CancellationToken));
        Assert.IsTrue(await target.SetTlsSrpAccountPasswordAsync("carol", "rotated", TestContext.CancellationToken));
        Assert.IsFalse(await target.SetTlsSrpAccountPasswordAsync("eve", "rotated", TestContext.CancellationToken));
        Assert.IsTrue(await target.RemoveProxyAccountAsync("bob", TestContext.CancellationToken));
        Assert.IsFalse(await target.RemoveProxyAccountAsync("bob", TestContext.CancellationToken));
        Assert.IsTrue(await target.RemoveTlsSrpAccountAsync("carol", TestContext.CancellationToken));
        Assert.IsFalse(await target.RemoveTlsSrpAccountAsync("carol", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ProxyAndTlsSrpAccounts_StoreAbsent_AreRefusedAsAConflict()
    {
        await using var serving = await ComposeAsync();
        var target = TargetOf(serving);

        var refusals = new[]
        {
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddProxyAccountAsync("bob", "pw", TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.RemoveProxyAccountAsync("bob", TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.AddTlsSrpAccountAsync("bob", "pw", TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.RemoveTlsSrpAccountAsync("bob", TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.SetProxyAccountPasswordAsync("bob", "pw", TestContext.CancellationToken)),
            await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.SetTlsSrpAccountPasswordAsync("bob", "pw", TestContext.CancellationToken)),
        };

        Assert.IsTrue(refusals.All(refusal => refusal.Kind == ControlRefusalKind.Conflict));
    }

    private static ComposedControlTarget TargetOf(ComposedServing serving) => new(serving.Events, serving.Faults, serving.Stores);

    private static ContentEntryKind FileKind(ComposedServing serving, string path) =>
        serving.Stores.Content.GetEntryKind(serving.Stores.Content.MapRequestPath(path));

    private async Task<ComposedServing> ComposeAsync(params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]), new StartTestSeams().Seams, TestContext.CancellationToken);
        return start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
    }
}
