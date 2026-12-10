using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A reset or restore of exactly one of the mail store and the accounts leaves the two agreeing
/// (ADR-0195 decision 4; BL-2291).
/// </summary>
[TestClass]
public sealed class ComposedStoresMailAgreementTests
{
    private const string Message = "Subject: one\r\n\r\nbody\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AnAccountsAloneReset_RetiresARunTimeAccountsMailAndReachesARemovedConfiguredOnes(bool asASet)
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        await AddBobWithAMessageAndRemoveAliceAsync(stores);
        var withBob = await stores.TakeSnapshotAsync(StoreKind.Accounts, TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await ResetAloneAsync(stores, StoreKind.Accounts, asASet);
        var aliceAfterReset = stores.ListMailboxes("alice").Outcome;
        var bobAfterReset = stores.ListMailboxes("bob").Outcome;
        var published = MailChanges(subscription);
        await stores.RestoreAsync(withBob, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.Found, aliceAfterReset);
        Assert.AreEqual(ComposedReadOutcome.NotFound, bobAfterReset);
        Assert.IsEmpty(published);
        Assert.AreEqual(1, stores.ListMailboxes("bob").Value!.Single().MessageCount);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("alice").Outcome);
    }

    [TestMethod]
    public async Task AnAccountsAloneRestoreNamedFromAWholeSnapshot_LeavesTheMailViewsTheAccountsAskFor()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        var atStart = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await AddBobWithAMessageAndRemoveAliceAsync(stores);

        await stores.RestoreAsync(atStart, [StoreKind.Accounts], TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("alice").Outcome);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AMailAloneReset_GivesARunTimeAccountAnEmptyInboxAndARemovedConfiguredOneNone(bool asASet)
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        await AddBobWithAMessageAndRemoveAliceAsync(stores);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await ResetAloneAsync(stores, StoreKind.Mail, asASet);

        AssertBobHasAnEmptyInboxAndAliceNone(stores);
        CollectionAssert.AreEqual(
            new (StoreChangeName, string)[] { (StoreChange.Reset, string.Empty), (StoreChange.Created, "bob/INBOX") }, MailChanges(subscription));
    }

    [TestMethod]
    [DataRow("a mail snapshot, whole")]
    [DataRow("a mail snapshot, named")]
    [DataRow("a whole snapshot, mail named")]
    public async Task AMailAloneRestore_GivesARunTimeAccountAnEmptyInboxAndARemovedConfiguredOneNone(string restore)
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        var mailAtStart = await stores.TakeSnapshotAsync(StoreKind.Mail, TestContext.CancellationToken);
        var allAtStart = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await AddBobWithAMessageAndRemoveAliceAsync(stores);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await (restore switch
        {
            "a mail snapshot, whole" => stores.RestoreAsync(mailAtStart, TestContext.CancellationToken),
            "a mail snapshot, named" => stores.RestoreAsync(mailAtStart, [StoreKind.Mail], TestContext.CancellationToken),
            _ => stores.RestoreAsync(allAtStart, [StoreKind.Mail], TestContext.CancellationToken),
        });

        AssertBobHasAnEmptyInboxAndAliceNone(stores);
        CollectionAssert.AreEqual(
            new (StoreChangeName, string)[] { (StoreChange.Restored, string.Empty), (StoreChange.Created, "bob/INBOX") }, MailChanges(subscription));
    }

    [TestMethod]
    public async Task ResetAsync_NamingBothMailAndAccounts_DoesNothingMoreThanTheirOwnResets()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        await AddBobWithAMessageAndRemoveAliceAsync(stores);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await stores.ResetAsync([StoreKind.Accounts, StoreKind.Mail], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new (StoreChangeName, string)[] { (StoreChange.Reset, string.Empty) }, MailChanges(subscription));
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("alice").Outcome);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    [TestMethod]
    public async Task AWholeInstanceResetAndRestore_DoNothingMoreThanTheStoresOwn()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        await AddBobWithAMessageAndRemoveAliceAsync(stores);
        var withBob = await stores.TakeSnapshotAsync(TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await stores.ResetAsync(TestContext.CancellationToken);
        await stores.RestoreAsync(withBob, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new (StoreChangeName, string)[] { (StoreChange.Reset, string.Empty), (StoreChange.Restored, string.Empty) }, MailChanges(subscription));
        Assert.AreEqual(1, stores.ListMailboxes("bob").Value!.Single().MessageCount);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("alice").Outcome);
    }

    [TestMethod]
    public async Task AMailAloneReset_LeavesARunTimeAccountOnNoMailSchemeWithoutAMailbox()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        stores.AddAccount(WebAccount("web"));
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new (StoreChangeName, string)[] { (StoreChange.Reset, string.Empty) }, MailChanges(subscription));
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("web").Outcome);
    }

    [TestMethod]
    public async Task AnAccountsAloneRestore_RetiresTheOwnerOfAnAccountThatNoLongerMayLogInOnAMailScheme()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        stores.AddAccount(WebAccount("bob"));
        var bobOnTheWebAlone = await stores.TakeSnapshotAsync(StoreKind.Accounts, TestContext.CancellationToken);
        stores.RemoveAccount("bob");
        stores.AddAccount(new Account("bob", "builder"));

        await stores.RestoreAsync(bobOnTheWebAlone, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    [TestMethod]
    public async Task AnAccountsAloneRestore_AfterARestoreOfBothStores_RetiresAHeldNameThatNoLongerQualifies()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        stores.AddAccount(new Account("bob", "builder"));
        var bobOnMail = await stores.TakeSnapshotAsync([StoreKind.Mail, StoreKind.Accounts], TestContext.CancellationToken);
        stores.RemoveAccount("bob");
        stores.AddAccount(WebAccount("bob"));
        var bobOnTheWebAlone = await stores.TakeSnapshotAsync(StoreKind.Accounts, TestContext.CancellationToken);
        await stores.RestoreAsync(bobOnMail, TestContext.CancellationToken);
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("bob").Outcome);

        await stores.RestoreAsync(bobOnTheWebAlone, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    [TestMethod]
    public async Task AMailAloneReset_AfterAnAccountsResetOfBothStores_LeavesAHeldNameThatStoppedQualifyingWithoutAMailbox()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        stores.AddAccount(WebAccount("bob"));
        var bobOnTheWeb = await stores.TakeSnapshotAsync([StoreKind.Mail, StoreKind.Accounts], TestContext.CancellationToken);
        stores.RemoveAccount("bob");
        stores.AddAccount(new Account("bob", "builder"));
        await stores.RestoreAsync(bobOnTheWeb, TestContext.CancellationToken);

        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("alice").Outcome);
    }

    [TestMethod]
    public async Task AnAccountsAloneReset_ReachesARemovedConfiguredMailboxOnNoMailScheme()
    {
        await using var serving = await ComposeAsync("--mail-domain", "example.com", "--mailbox", "ann@example.com:s;protocols=http");
        var stores = serving.Stores;
        stores.RemoveAccount("ann@example.com");

        await stores.ResetAsync(StoreKind.Accounts, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("ann@example.com").Outcome);
    }

    [TestMethod]
    public async Task AFailureToMakeTheMailOwnersAgree_IsReportedAsTheMailStores()
    {
        var clock = new ManualTimeProvider();
        await using var serving = await ComposeAsync(clock, "-u", "alice:secret");
        var stores = serving.Stores;
        stores.AddAccount(new Account("bob", "builder"));
        // The last second a UIDVALIDITY can hold: the reset gives it to alice's INBOX and none is left for bob's.
        clock.Advance(DateTimeOffset.FromUnixTimeSeconds(uint.MaxValue) - clock.GetUtcNow());

        var failure = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken));

        Assert.AreEqual(StoreName.Mail, failure.Store);
        StringAssert.StartsWith(failure.Message, "Mail: the store could not be reset. ");
        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("alice").Outcome);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    [TestMethod]
    public async Task AMailAloneReset_PassesOverAnAddedNameNoAccountMayOwnMailUnder()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        Assert.ThrowsExactly<ArgumentException>(() => stores.AddAccount(new Account(MailboxStore.SharedFolderOwnerName, "pw")));
        stores.AddAccount(new Account(string.Empty, "token"));

        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.Found, stores.ListMailboxes("alice").Outcome);
    }

    [TestMethod]
    public async Task RemoveAccount_WhileTheMailOwnersAreMadeToAgree_WaitsAndLeavesNoMailView()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var events = new ActingEventPublisher();
        var stores = TestComposedStores.Create(
            serving.Stores.Content,
            serving.Stores.MetadataIndex,
            new MailboxStore(["alice"], allowAnonymous: false, TimeProvider.System, events: events),
            serving.Stores.Bus,
            new AccountBook([new Account("alice", "secret")]));
        stores.AddAccount(new Account("bob", "builder"));
        var removal = new Thread(() => stores.RemoveAccount("bob"));
        var removedMidway = true;
        var heldMidway = false;
        // The reset drops bob's owner, so the agreement makes it again and publishes Created while it runs.
        events.OnCreated = () =>
        {
            removal.Start();
            removedMidway = removal.Join(TimeSpan.FromMilliseconds(200));
            heldMidway = stores.Accounts.UserNames.Contains("bob");
        };

        await stores.ResetAsync(StoreKind.Mail, TestContext.CancellationToken);
        removal.Join();

        Assert.IsFalse(removedMidway);
        Assert.IsTrue(heldMidway);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("bob").Outcome);
    }

    // Runs OnCreated, once set, when a mailbox is made.
    private sealed class ActingEventPublisher : ISurlEventPublisher
    {
        public Action? OnCreated { get; set; }

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent)
        {
            if (surlEvent is StoreChangedEvent { Change.Text: "created" } && OnCreated is { } act)
            {
                OnCreated = null;
                act();
            }
        }
    }

    private static Account WebAccount(string userName) =>
        new(userName, "pw") { Schemes = new HashSet<string> { "http" } };

    private async Task AddBobWithAMessageAndRemoveAliceAsync(ComposedStores stores)
    {
        stores.AddAccount(new Account("bob", "builder"));
        await stores.SeedMailAsync("bob@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);
        stores.RemoveAccount("alice");
    }

    private Task ResetAloneAsync(ComposedStores stores, StoreKind store, bool asASet) =>
        asASet
            ? stores.ResetAsync([store], TestContext.CancellationToken)
            : stores.ResetAsync(store, TestContext.CancellationToken);

    private static void AssertBobHasAnEmptyInboxAndAliceNone(ComposedStores stores)
    {
        var inbox = stores.ListMailboxes("bob").Value!.Single();
        Assert.AreEqual("INBOX", inbox.Name);
        Assert.AreEqual(0, inbox.MessageCount);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("alice").Outcome);
    }

    private static (StoreChangeName, string)[] MailChanges(SurlEventSubscription subscription)
    {
        List<(StoreChangeName, string)> changes = [];
        while (subscription.TryRead(out var next))
        {
            if (next is StoreChangedEvent { Store: { Text: "mail" } } changed)
            {
                changes.Add((changed.Change, changed.Name!));
            }
        }

        return [.. changes];
    }

    private Task<ComposedServing> ComposeAsync(params string[] options) =>
        ComposeAsync(TimeProvider.System, options);

    private async Task<ComposedServing> ComposeAsync(TimeProvider timeProvider, params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with
            {
                TimeProvider = timeProvider,
                ContentWithoutDataDirectory = new InMemoryContentFileSystem(timeProvider),
            },
            TestContext.CancellationToken);
        return start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
    }
}
