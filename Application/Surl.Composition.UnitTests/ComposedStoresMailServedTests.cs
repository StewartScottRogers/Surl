using System.Text;
using Surl.Cli;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Mail options a started server turns into the mail store - the delivered-to option, a configured mailbox's folders and
/// uses, a mailbox on no mail scheme - and a password the control target changes while the owner's messages stay
/// (ADR-0200, BL-2470 and BL-2480).
/// </summary>
[TestClass]
public sealed class ComposedStoresMailServedTests
{
    private const string Message = "Subject: one\r\n\r\nbody\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task MailDeliveredToEnabled_FollowsTheMailDeliveredToOption(bool on)
    {
        await using var serving = await ComposeAsync(on ? ["-u", "alice:secret", "--mail-delivered-to"] : ["-u", "alice:secret"]);

        Assert.AreEqual(on, serving.Stores.MailDeliveredToEnabled);
    }


    [TestMethod]
    public async Task SetAccountPasswordAsync_ForAnExistingName_KeepsTheOwnersMessages()
    {
        await using var serving = await ComposeAsync("-u", "alice:secret");
        var stores = serving.Stores;
        await stores.SeedMailAsync("alice@example.com", Encoding.ASCII.GetBytes(Message), TestContext.CancellationToken);
        var target = new ComposedControlTarget(serving.Events, serving.Faults, stores);

        await target.SetAccountPasswordAsync("alice", "changed", TestContext.CancellationToken);

        Assert.AreEqual(1, stores.ListMailboxes("alice").Value!.Single().MessageCount);
    }


    [TestMethod]
    public async Task ListMailboxes_AConfiguredUse_IsListedAndSurvivesAResetButACreatedUseDoesNot()
    {
        await using var serving = await ComposeAsync("--mail-domain", "example.com", "--mailbox", "ann@example.com:s;folders=Sent=sent,Work", "--user", "bob:pw");
        var stores = serving.Stores;
        var view = stores.Mail.ViewFor("ann@example.com");
        Assert.AreEqual(MailStoreOutcome.Succeeded, stores.Mail.CreateMailbox(view, "Old", null, "archive"));

        var before = stores.ListMailboxes("ann@example.com").Value!;
        Assert.AreEqual(@"\Sent", before.Single(box => box.Name == "Sent").Use);
        Assert.IsNull(before.Single(box => box.Name == "Work").Use);
        Assert.AreEqual(@"\Archive", before.Single(box => box.Name == "Old").Use);

        await stores.ResetAsync(TestContext.CancellationToken);

        var after = stores.ListMailboxes("ann@example.com").Value!;
        Assert.AreEqual(@"\Sent", after.Single(box => box.Name == "Sent").Use);
        Assert.IsNull(after.Single(box => box.Name == "INBOX").Use);
        Assert.IsFalse(after.Any(box => box.Name == "Old"));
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

    private async Task<ComposedServing> ComposeAsync(params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);
        return start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
    }
}
