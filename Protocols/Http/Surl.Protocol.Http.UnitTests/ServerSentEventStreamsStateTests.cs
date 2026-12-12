using System.Text;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>The streams' settings, reset, snapshot and restore, and the connection record (ADR-0220 decisions 7 and 8).</summary>
[TestClass]
public sealed class ServerSentEventStreamsStateTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ServerSentEventFile File(string text) => ServerSentEventFile.Parse(text);

    private static ServerSentEventResponseBody Body(
        ServerSentEventStreams streams, ServerSentEventStream stream, int first = 0, long? cutAfter = null, List<long>? sent = null, TimeProvider? clock = null)
    {
        var connection = streams.BeginConnection(stream, null, ServerSentEventResume.Fresh, first);
        return new(stream, first, clock ?? TimeProvider.System, streams.TryEnterReader(CancellationToken.None)!, cutAfter, () => { }, connection, sent is null ? null : sent.Add);
    }

    private static ValueTask Discard(ReadOnlyMemory<byte> piece, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    [TestMethod]
    public void Add_RetryMilliseconds_OverridesTheFilesRetryAndIsRangeChecked()
    {
        var streams = new ServerSentEventStreams();

        var stream = streams.Add("/a", File("retry: 10\n\n"), false, retryMilliseconds: 5);
        Assert.AreEqual(5, stream.RetryMilliseconds);
        Assert.AreEqual(10, streams.Add("/b", File("retry: 10\n\n"), false).RetryMilliseconds);
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/c", File(string.Empty), false, retryMilliseconds: -1));
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/c", File(string.Empty), false, retryMilliseconds: 3_600_001));
    }

    [TestMethod]
    public void ResumeFrom_NoIdKnownIdAndUnknownId_AreFreshAfterEventAndRestarted()
    {
        var stream = new ServerSentEventStreams().Add("/e", File("id: 1\ndata: a\n\n"), false);

        Assert.AreEqual((0, ServerSentEventResume.Fresh), stream.ResumeFrom(null));
        Assert.AreEqual((0, ServerSentEventResume.Fresh), stream.ResumeFrom(string.Empty));
        Assert.AreEqual((1, ServerSentEventResume.AfterEvent), stream.ResumeFrom("1"));
        Assert.AreEqual((0, ServerSentEventResume.Restarted), stream.ResumeFrom("9"));
    }

    [TestMethod]
    public void Reset_RemovesStreamsAndReturnsAKeptOneToItsStartItemsNotEnded()
    {
        var streams = new ServerSentEventStreams();
        var dropped = streams.Add("/dropped", File("data: x\n\n"), false);
        var kept = streams.Add("/kept", File("data: a\n\n"), true, keepOnReset: true);
        kept.Append(ServerSentEvent.CreateEvent("b"));
        kept.End();

        streams.Reset();

        Assert.IsFalse(streams.TryGet("/dropped", out _));
        Assert.IsTrue(dropped.Ended);
        Assert.IsTrue(kept.Ended);
        Assert.IsTrue(streams.TryGet("/kept", out var again));
        Assert.AreNotSame(kept, again);
        Assert.AreEqual(1, again.ItemCount);
        Assert.IsFalse(again.Ended);
        Assert.IsTrue(again.Open);
        Assert.IsTrue(again.KeepOnReset);
    }

    [TestMethod]
    public void Reset_ForgetsTheConnections()
    {
        var streams = new ServerSentEventStreams();
        streams.BeginConnection(streams.Add("/e", File(string.Empty), false), null, ServerSentEventResume.Fresh, 0);

        streams.Reset();

        Assert.AreEqual(0, streams.Connections.Count);
    }

    [TestMethod]
    public void Snapshot_ThenRestore_GivesBackAddedEventsTheEndedFlagAndSettingsAndEndsTheOldStream()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File("retry: 7\n\nid: 1\ndata: a\n\n"), true, 100, 200, keepOnReset: true);
        stream.Append(ServerSentEvent.CreateEvent("b", "2"));
        var (restore, byteCount) = streams.TakeSnapshot();
        stream.End();
        streams.Reset();
        streams.Add("/other", File(string.Empty), false);

        restore();

        Assert.AreEqual("id: 1\ndata: a\n\n".Length + "id: 2\ndata: b\n\n".Length, byteCount);
        Assert.IsFalse(streams.TryGet("/other", out _));
        Assert.IsTrue(streams.TryGet("/e", out var back));
        CollectionAssert.AreEqual(new[] { "1", "2" }, back.Items.Select(item => item.Id).ToArray());
        Assert.AreEqual((true, false, 7, 100, 200, true), (back.Open, back.Ended, back.RetryMilliseconds, back.PaceMilliseconds, back.KeepAliveMilliseconds, back.KeepOnReset));
    }

    [TestMethod]
    public void Restore_OfAnEndedStream_IsEnded()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File("data: a\n\n"), false);
        stream.End();
        var (restore, _) = streams.TakeSnapshot();

        restore();

        Assert.IsTrue(streams.TryGet("/e", out var back));
        Assert.IsTrue(back.Ended);
    }

    [TestMethod]
    public void BeginConnection_PastTheMost_DropsTheOldest()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File(string.Empty), false);

        for (var count = 0; count < ServerSentEventStreams.MaxConnections + 1; count++)
        {
            streams.BeginConnection(stream, count.ToString(System.Globalization.CultureInfo.InvariantCulture), ServerSentEventResume.Fresh, 0);
        }

        var held = streams.Connections;
        Assert.AreEqual(ServerSentEventStreams.MaxConnections, held.Count);
        Assert.AreEqual("1", held[0].LastEventId);
        Assert.AreEqual(ServerSentEventStreams.MaxConnections + 1, stream.ReaderCount);
        Assert.AreEqual("/e", held[0].Path);
    }

    [TestMethod]
    public async Task WriteAsync_ToTheEnd_RecordsEventsBytesAndFinishedAndCountsTheHeadInTheFirstItem()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File("retry: 5\n\ndata: a\n\n: c\n\n"), false);
        List<long> sent = [];

        await Body(streams, stream, sent: sent).WriteAsync(Discard, Token);

        CollectionAssert.AreEqual(new long[] { "retry: 5\n\n".Length + "data: a\n\n".Length, ": c\n\n".Length }, sent);
        var connection = streams.Connections.Single();
        Assert.AreEqual((2, ServerSentEventConnectionState.Finished), (connection.EventsSent, connection.State));
        Assert.AreEqual(0, stream.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_OfAStreamEndedWhileOpen_IsEnded()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File(string.Empty), true);
        var writing = Body(streams, stream).WriteAsync(Discard, Token);

        stream.End();
        await writing;

        Assert.AreEqual(ServerSentEventConnectionState.Ended, streams.Connections.Single().State);
    }

    [TestMethod]
    public async Task WriteAsync_AnOpenStreamTheClientLeaves_IsDropped()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File(string.Empty), true);
        using var leaves = new CancellationTokenSource();
        var writing = Body(streams, stream).WriteAsync(Discard, leaves.Token);

        await leaves.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => writing);
        Assert.AreEqual(ServerSentEventConnectionState.Dropped, streams.Connections.Single().State);
        Assert.AreEqual(0, stream.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_CutByAFault_PublishesOnlyWholePiecesAndIsDroppedWithThePartialBytesCounted()
    {
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File("data: a\n\ndata: b\n\n"), false);
        List<long> sent = [];
        var cutAfter = "data: a\n\n".Length + 3;

        await Assert.ThrowsAsync<IOException>(() => Body(streams, stream, cutAfter: cutAfter, sent: sent).WriteAsync(Discard, Token));

        CollectionAssert.AreEqual(new long[] { "data: a\n\n".Length }, sent);
        var connection = streams.Connections.Single();
        Assert.AreEqual((1, (long)cutAfter, ServerSentEventConnectionState.Dropped), (connection.EventsSent, connection.BytesSent, connection.State));
    }

    [TestMethod]
    public async Task WriteAsync_AKeepAlive_CountsAsAnItemSent()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero));
        var streams = new ServerSentEventStreams();
        var stream = streams.Add("/e", File(string.Empty), true, 0, 100);
        List<long> sent = [];
        var writing = Body(streams, stream, sent: sent, clock: clock).WriteAsync(Discard, Token);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        await HttpServerHarness.WaitForTimersAsync(clock, 1);
        stream.End();
        await writing;

        CollectionAssert.AreEqual(new long[] { Encoding.UTF8.GetByteCount(": keep-alive\n\n") }, sent);
        Assert.AreEqual(1, streams.Connections.Single().EventsSent);
    }
}
