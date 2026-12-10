using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The SignalR connections, Socket.IO sessions and CoAP observers and uploads under whole-instance reset, snapshot and
/// restore of the sessions store (ADR-0167 decisions 2 and 3; BL-2535), over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
[TestClass]
public sealed class ConnectionSessionStoreTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Sessions_ResetAndRestore_PublishOneChangeEachNamedForSignalRSocketIoAndCoapAndSnapshotHoldsNothing()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var start = await SurlServerComposition.ComposeAsync(CommandLineParser.Parse(["--allow-anonymous", "mcp://127.0.0.1:0"], ["mcp"]).CommandLine!, seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var sessions = await serving.Stores.TakeSnapshotAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await serving.Stores.ResetAsync(StoreKind.Sessions, TestContext.CancellationToken);
        await serving.Stores.RestoreAsync(sessions, TestContext.CancellationToken);

        List<(StoreChangeName, string?)> changes = [];
        while (subscription.TryRead(out var surlEvent))
        {
            var change = (StoreChangedEvent)surlEvent!;
            if (change.Name is "signalr" or "socketio" or "coap")
            {
                changes.Add((change.Change, change.Name));
            }
        }

        Assert.AreEqual(0, sessions.ByteCount);
        CollectionAssert.AreEqual(
            new (StoreChangeName, string?)[]
            {
                (StoreChange.Reset, "signalr"),
                (StoreChange.Reset, "socketio"),
                (StoreChange.Reset, "coap"),
                (StoreChange.Restored, "signalr"),
                (StoreChange.Restored, "socketio"),
                (StoreChange.Restored, "coap"),
            },
            changes);
    }

    [TestMethod]
    public void For_NoServer_IsNull() =>
        Assert.IsNull(ConnectionSessionStoreRegistration.For("signalr", isComposed: false, () => Task.CompletedTask, new SurlEventStream(TimeProvider.System)));
}
