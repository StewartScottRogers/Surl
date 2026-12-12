using System.Text;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>sse</c> store reaching a composed HTTP server (ADR-0220 decisions 4 to 8, BL-2719): a stream built entirely from
/// <c>--seed</c>, an event added while a response is open, and the stream ended on cue, over <see cref="FakeListenerFactory"/>
/// and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly StoreName EventStreamStoreName = new("sse");

    [TestMethod]
    public async Task ComposeAsync_HttpInstance_HoldsTheSseStoreWithItsFiveOperationsAndNoStreams()
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--allow-anonymous", "http://127.0.0.1:0/"), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        var store = serving.Stores.DescribeStores().Single(held => held.Store == EventStreamStoreName);

        CollectionAssert.AreEqual(
            new[] { "add_stream", "add_event", "end_stream", "list_streams", "read_connections" }, store.Operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_AnInstanceServingNoHttp_HoldsNoSseStore()
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--allow-anonymous", "ftp://127.0.0.1:0/"), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        Assert.IsFalse(serving.Stores.DescribeStores().Any(held => held.Store == EventStreamStoreName));
    }

    [TestMethod]
    public async Task ComposeAsync_AStreamSeededWithNoFileThatIsEnded_AnswersTheNextGetWith204()
    {
        var reply = await ReplyToEventStreamRequestAsync(
            (_, _) => Task.CompletedTask, "--seed", "sse:add_stream;path=/events;open=true", "--seed", "sse:end_stream;path=/events");

        StringAssert.StartsWith(reply, "HTTP/1.1 204 ");
    }

    [TestMethod]
    public async Task ComposeAsync_AnEventAddedAndTheStreamEndedWhileTheResponseIsOpen_ReachesTheReaderAndEndsTheResponse()
    {
        var reply = await ReplyToEventStreamRequestAsync(
            async (serving, subscription) =>
            {
                await WaitForReaderAsync(subscription);
                await RunStoreOperationAsync(serving, "add_event", ("path", "/events"), ("data", "live"), ("id", "7"));
                await RunStoreOperationAsync(serving, "end_stream", ("path", "/events"));
            },
            "--seed", "sse:add_stream;path=/events;open=true");

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, "id: 7\ndata: live\n\n");
        StringAssert.EndsWith(reply, "0\r\n\r\n");
    }

    // Waits, on the instance's own event stream, until a reader has connected, so the event is added while the response is open.
    private async Task WaitForReaderAsync(SurlEventSubscription subscription)
    {
        await foreach (var published in subscription.ReadAllAsync(TestContext.CancellationToken))
        {
            if (published is StoreChangedEvent { Store.Text: "sse" } change && change.Change.Text == "connected")
            {
                return;
            }
        }
    }

    private Task RunStoreOperationAsync(ComposedServing serving, string operation, params (string Name, string Value)[] given) =>
        serving.Stores.RunOperationAsync(
            EventStreamStoreName,
            operation,
            given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value), StringComparer.Ordinal),
            new NullStoreResultWriter(),
            TestContext.CancellationToken);

    private async Task<string> ReplyToEventStreamRequestAsync(Func<ComposedServing, SurlEventSubscription, Task> whileServing, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(EventsRequest));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await whileServing(serving, subscription);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }

    private sealed class NullStoreResultWriter : IStoreResultWriter
    {
        public void Text(string name, string? value)
        {
        }

        public void Number(string name, long value)
        {
        }

        public void Flag(string name, bool value)
        {
        }

        public void Bytes(string name, ReadOnlyMemory<byte> value)
        {
        }

        public void BeginList(string name)
        {
        }

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }
}
