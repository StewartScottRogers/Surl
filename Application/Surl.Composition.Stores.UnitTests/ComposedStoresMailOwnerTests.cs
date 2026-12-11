using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// An account added or removed while the server runs gets or loses its mail-store owner (ADR-0185, BL-1452).
/// </summary>
[TestClass]
public sealed class ComposedStoresMailOwnerTests
{
    private const string Message = "Subject: one\r\n\r\nbody\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AddAccount_AMailAccount_CanBeSeededAndHasAnInbox()
    {
        await using var serving = await ComposeAsync();
        var stores = serving.Stores;

        stores.AddAccount(new Account("task-1", "pw"));
        var seeded = await stores.SeedMailAsync("task-1@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);

        Assert.AreEqual(MailRecipientLookup.Deliverable, seeded.Recipient);
        Assert.AreEqual("INBOX", stores.ListMailboxes("task-1").Value!.Single().Name);
    }

    [TestMethod]
    public async Task SeedMailAsync_PublishesDeliveredForHoldingTheRecipientAddress()
    {
        await using var serving = await ComposeAsync();
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await serving.Stores.SeedMailAsync("<alice@example.com>", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);

        var seeded = new List<StoreChangedEvent>();
        while (subscription.TryRead(out var next))
        {
            if (next is StoreChangedEvent { Store: { Text: "mail" }, Change.Text: "seeded" } change)
            {
                seeded.Add(change);
            }
        }

        CollectionAssert.AreEqual(new[] { "alice@example.com" }, seeded.Single().DeliveredFor!.ToArray());
    }

    [TestMethod]
    public async Task AddAccount_AnAccountRestrictedToANonMailScheme_GetsNoOwner()
    {
        await using var serving = await ComposeAsync();
        var stores = serving.Stores;

        stores.AddAccount(new Account("web", "pw") { Schemes = new HashSet<string> { "http" } });

        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("web").Outcome);
    }

    [TestMethod]
    public async Task RemoveAccount_AStartTimeAccount_RetiresItsOwner()
    {
        await using var serving = await ComposeAsync();
        var stores = serving.Stores;

        Assert.IsTrue(stores.RemoveAccount("alice"));
        Assert.IsFalse(stores.RemoveAccount("alice"));
        var seeded = await stores.SeedMailAsync("alice@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);

        Assert.AreEqual(MailRecipientLookup.NoSuchAccount, seeded.Recipient);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("alice").Outcome);
    }

    [TestMethod]
    public async Task ResetAsync_AfterAnAddAndARemove_LeavesMailOwnersAndAccountsConsistent()
    {
        await using var serving = await ComposeAsync();
        var stores = serving.Stores;
        stores.AddAccount(new Account("task-1", "pw"));
        stores.RemoveAccount("alice");

        await stores.ResetAsync(TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "alice" }, stores.Accounts.UserNames.ToArray());
        Assert.AreEqual("INBOX", stores.ListMailboxes("alice").Value!.Single().Name);
        Assert.AreEqual(ComposedReadOutcome.NotFound, stores.ListMailboxes("task-1").Outcome);
        Assert.AreEqual(MailRecipientLookup.NoSuchAccount,
            (await stores.SeedMailAsync("task-1@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken)).Recipient);
    }

    private static Task<TestStoreInstance> ComposeAsync(TimeProvider? timeProvider = null) =>
        Task.FromResult(TestStoreInstance.Create(accounts: [new Account("alice", "secret")], timeProvider: timeProvider));
}
