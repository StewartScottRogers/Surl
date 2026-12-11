using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The OCI registry's open upload sessions and tokens under whole-instance reset, snapshot and restore
/// (ADR-0167 decisions 2, 3 and 5; BL-1232), over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
[TestClass]
public sealed class OciStoreTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Stores_ResetAndRestore_PublishOneChangeEachNamedOciForUploadsAndSessionsAndSnapshotsHoldNothing()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var start = await SurlServerComposition.ComposeAsync(CommandLineParser.Parse(["--allow-anonymous", "--oci-plaintext", "oci://127.0.0.1:0"], ["oci"]).CommandLine!, seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var uploads = await serving.Stores.TakeSnapshotAsync(StoreKind.Uploads, TestContext.CancellationToken);
        var sessions = await serving.Stores.TakeSnapshotAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await serving.Stores.ResetAsync(StoreKind.Uploads, TestContext.CancellationToken);
        await serving.Stores.ResetAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await serving.Stores.RestoreAsync(uploads, TestContext.CancellationToken);
        await serving.Stores.RestoreAsync(sessions, TestContext.CancellationToken);

        List<(StoreName, StoreChangeName, string?)> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            var change = (StoreChangedEvent)surlEvent!;
            if (change.Name == "oci")
            {
                changes.Add((change.Store, change.Change, change.Name));
            }
        }

        Assert.AreEqual(0, uploads.ByteCount);
        Assert.AreEqual(0, sessions.ByteCount);
        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName, string?)[]
            {
                (StoreKind.Uploads, StoreChange.Reset, "oci"),
                (StoreKind.Sessions, StoreChange.Reset, "oci"),
                (StoreKind.Uploads, StoreChange.Restored, "oci"),
                (StoreKind.Sessions, StoreChange.Restored, "oci"),
            },
            changes);
    }
}
