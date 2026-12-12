using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>What a reader of an event stream publishes and records (ADR-0220 decisions 7 and 8): reconnections, events sent, connections.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private static List<(string Change, string Name, long? ByteCount, long? ExchangeId)> StreamChanges(RecordingSurlEventPublisher published) =>
        [.. published.Events.OfType<StoreChangedEvent>().Where(change => change.Store.Text == "sse").Select(change => (change.Change.Text, change.Name, change.ByteCount, change.ExchangeId))];

    [TestMethod]
    public async Task AnswerAsync_ANewReader_PublishesConnectedThenEventSentWithTheHeadInTheFirstAndRecordsTheConnection()
    {
        var streams = StreamsWith("retry: 50\n\n" + TwoEvents);
        var published = new RecordingSurlEventPublisher();

        var answer = await StreamAnswerer(streams, published: published).AnswerAsync(StreamRequest(), TestContext.CancellationToken);
        await BodyTextOfAsync(answer);

        CollectionAssert.AreEqual(
            new (string, string, long?, long?)[]
            {
                ("connected", "/events", null, 1),
                ("event_sent", "/events", "retry: 50\n\n".Length + "id: 1\ndata: one\n\n".Length, 1),
                ("event_sent", "/events", "id: 2\ndata: two\n\n".Length, 1),
            },
            StreamChanges(published));
        var connection = streams.Connections.Single();
        Assert.AreEqual((ServerSentEventResume.Fresh, null, 0, 2, ServerSentEventConnectionState.Finished), (connection.Resume, connection.LastEventId, connection.FirstEventIndex, connection.EventsSent, connection.State));
        Assert.AreEqual("retry: 50\n\n".Length + TwoEvents.Length, connection.BytesSent);
    }

    [TestMethod]
    public async Task AnswerAsync_AKnownLastEventId_PublishesResumed()
    {
        var streams = StreamsWith(TwoEvents + "id: 3\ndata: three\n\n");
        var published = new RecordingSurlEventPublisher();

        var answer = await StreamAnswerer(streams, published: published).AnswerAsync(StreamRequest(lastEventId: "1"), TestContext.CancellationToken);
        await BodyTextOfAsync(answer);

        Assert.AreEqual("resumed", StreamChanges(published)[0].Change);
        var connection = streams.Connections.Single();
        Assert.AreEqual((ServerSentEventResume.AfterEvent, "1", 1), (connection.Resume, connection.LastEventId, connection.FirstEventIndex));
    }

    [TestMethod]
    public async Task AnswerAsync_AnUnknownLastEventId_PublishesRestarted()
    {
        var streams = StreamsWith(TwoEvents);
        var published = new RecordingSurlEventPublisher();

        var answer = await StreamAnswerer(streams, published: published).AnswerAsync(StreamRequest(lastEventId: "nope"), TestContext.CancellationToken);
        await BodyTextOfAsync(answer);

        Assert.AreEqual("restarted", StreamChanges(published)[0].Change);
        Assert.AreEqual(ServerSentEventResume.Restarted, streams.Connections.Single().Resume);
    }

    [TestMethod]
    public async Task AnswerAsync_AHeadOfAStream_PublishesAndRecordsNothing()
    {
        var streams = StreamsWith(TwoEvents);
        var published = new RecordingSurlEventPublisher();

        await StreamAnswerer(streams, published: published).AnswerAsync(StreamRequest("HEAD"), TestContext.CancellationToken);

        Assert.AreEqual(0, StreamChanges(published).Count);
        Assert.AreEqual(0, streams.Connections.Count);
    }
}
