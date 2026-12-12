using System.Text;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>The body of one response to a stream path: its pieces, resume, waiting, keep-alives, pace and cut (ADR-0220 decisions 3 to 5, 9 and 10).</summary>
[TestClass]
public sealed class ServerSentEventResponseBodyTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ServerSentEventStream StreamOf(string text, bool open = false, int pace = 0, int keepAlive = 0) =>
        new ServerSentEventStreams().Add("/e", ServerSentEventFile.Parse(text), open, pace, keepAlive);

    private sealed class Pieces
    {
        public List<string> Written { get; } = [];

        public ValueTask WriteAsync(ReadOnlyMemory<byte> piece, CancellationToken cancellationToken)
        {
            if (!piece.IsEmpty)
            {
                lock (Written)
                {
                    Written.Add(Encoding.UTF8.GetString(piece.Span));
                }
            }

            return ValueTask.CompletedTask;
        }

        public int Count
        {
            get
            {
                lock (Written)
                {
                    return Written.Count;
                }
            }
        }
    }

    private static ServerSentEventResponseBody BodyOf(ServerSentEventStream stream, int first, TimeProvider clock, ServerSentEventStreams readers, long? cutAfter = null, Action? onCut = null) =>
        new(stream, first, clock, readers.TryEnterReader(CancellationToken.None)!, cutAfter, onCut ?? (() => { }));

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(1, Token);
        }
    }

    [TestMethod]
    public async Task WriteAsync_AFiniteStream_WritesTheRetryHeadThenEachItemAsOnePieceAndGivesBackThePlace()
    {
        var stream = StreamOf("retry: 100\n\nid: 1\ndata: a\n\n: note\n\nid: 2\nevent: tick\ndata: b\n\n");
        var readers = new ServerSentEventStreams();
        var pieces = new Pieces();

        await BodyOf(stream, 0, TimeProvider.System, readers).WriteAsync(pieces.WriteAsync, Token);

        CollectionAssert.AreEqual(new[] { "retry: 100\n\n", "id: 1\ndata: a\n\n", ": note\n\n", "id: 2\nevent: tick\ndata: b\n\n" }, pieces.Written);
        Assert.AreEqual(0, readers.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_FromAResumeIndexWithNoRetry_WritesOnlyTheItemsAfterIt()
    {
        var stream = StreamOf("id: 1\ndata: a\n\nid: 2\ndata: b\n\n");
        var pieces = new Pieces();

        await BodyOf(stream, 1, TimeProvider.System, new ServerSentEventStreams()).WriteAsync(pieces.WriteAsync, Token);

        CollectionAssert.AreEqual(new[] { "id: 2\ndata: b\n\n" }, pieces.Written);
    }

    [TestMethod]
    public async Task WriteAsync_AnOpenStream_WaitsForEachAddedItemAndFinishesWhenTheStreamEnds()
    {
        var stream = StreamOf("data: a\n\n", open: true);
        var pieces = new Pieces();
        var readers = new ServerSentEventStreams();
        var writing = BodyOf(stream, 0, TimeProvider.System, readers).WriteAsync(pieces.WriteAsync, Token);

        await WaitUntilAsync(() => pieces.Count == 1);
        Assert.IsFalse(writing.IsCompleted);
        Assert.AreEqual(1, readers.ReaderCount);
        stream.Append(ServerSentEvent.CreateEvent("b", "2"));
        await WaitUntilAsync(() => pieces.Count == 2);
        stream.End();
        await writing;

        CollectionAssert.AreEqual(new[] { "data: a\n\n", "id: 2\ndata: b\n\n" }, pieces.Written);
        Assert.AreEqual(0, readers.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_AnOpenStreamWhoseClientLeaves_ThrowsCancelledAndGivesBackThePlace()
    {
        var stream = StreamOf(string.Empty, open: true);
        var readers = new ServerSentEventStreams();
        using var leaves = new CancellationTokenSource();
        var writing = BodyOf(stream, 0, TimeProvider.System, readers).WriteAsync(new Pieces().WriteAsync, leaves.Token);

        await leaves.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => writing);
        Assert.AreEqual(0, readers.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_AnOpenStreamWithAKeepAlive_WritesTheCommentWhenTheTimePassesWithNothingWritten()
    {
        var clock = new ManualTimeProvider(Start);
        var stream = StreamOf("data: a\n\n", open: true, keepAlive: 100);
        var pieces = new Pieces();
        var writing = BodyOf(stream, 0, clock, new ServerSentEventStreams()).WriteAsync(pieces.WriteAsync, Token);

        await WaitUntilAsync(() => pieces.Count == 1);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);
        clock.Advance(TimeSpan.FromMilliseconds(99));
        Assert.AreEqual(1, pieces.Count);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntilAsync(() => pieces.Count == 2);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);
        stream.Append(ServerSentEvent.CreateEvent("b"));
        await WaitUntilAsync(() => pieces.Count == 3);
        stream.End();
        await writing;

        CollectionAssert.AreEqual(new[] { "data: a\n\n", ": keep-alive\n\n", "data: b\n\n" }, pieces.Written);
    }

    [TestMethod]
    public async Task WriteAsync_AKeepAliveStreamWhoseClientLeaves_ThrowsCancelledNotAKeepAlive()
    {
        var clock = new ManualTimeProvider(Start);
        var stream = StreamOf(string.Empty, open: true, keepAlive: 100);
        var pieces = new Pieces();
        using var leaves = new CancellationTokenSource();
        var writing = BodyOf(stream, 0, clock, new ServerSentEventStreams()).WriteAsync(pieces.WriteAsync, leaves.Token);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);

        await leaves.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => writing);
        Assert.AreEqual(0, pieces.Count);
    }

    [TestMethod]
    public async Task WriteAsync_AStreamWithAPace_WaitsOnTheClockBetweenTheEventsItReplaysOnly()
    {
        var clock = new ManualTimeProvider(Start);
        var stream = StreamOf("data: a\n\ndata: b\n\ndata: c\n\n", open: true, pace: 500);
        var pieces = new Pieces();
        var writing = BodyOf(stream, 0, clock, new ServerSentEventStreams()).WriteAsync(pieces.WriteAsync, Token);

        await WaitUntilAsync(() => pieces.Count == 1);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Assert.AreEqual(1, pieces.Count);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await WaitUntilAsync(() => pieces.Count == 2);
        await HttpServerHarness.WaitForTimersAsync(clock, 1);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        await WaitUntilAsync(() => pieces.Count == 3);
        stream.Append(ServerSentEvent.CreateEvent("d"));
        await WaitUntilAsync(() => pieces.Count == 4);
        stream.End();
        await writing;

        Assert.AreEqual("data: d\n\n", pieces.Written[3]);
    }

    [TestMethod]
    public async Task WriteAsync_ACutInsideAnItem_WritesTheBytesUpToTheCutPublishesItAndThrows()
    {
        var stream = StreamOf("retry: 5\n\ndata: abcdef\n\n");
        var readers = new ServerSentEventStreams();
        var pieces = new Pieces();
        var cuts = 0;

        var thrown = await Assert.ThrowsAsync<IOException>(() =>
            BodyOf(stream, 0, TimeProvider.System, readers, cutAfter: 16, () => cuts++).WriteAsync(pieces.WriteAsync, Token));

        Assert.Contains("16 bytes", thrown.Message, StringComparison.Ordinal);
        CollectionAssert.AreEqual(new[] { "retry: 5\n\n", "data: " }, pieces.Written);
        Assert.AreEqual(1, cuts);
        Assert.AreEqual(0, readers.ReaderCount);
    }

    [TestMethod]
    public async Task WriteAsync_ACutPastTheEndOfTheStream_NeverCuts()
    {
        var pieces = new Pieces();

        await BodyOf(StreamOf("data: a\n\n"), 0, TimeProvider.System, new ServerSentEventStreams(), cutAfter: 9, () => Assert.Fail("cut")).WriteAsync(pieces.WriteAsync, Token);

        CollectionAssert.AreEqual(new[] { "data: a\n\n" }, pieces.Written);
    }
}
