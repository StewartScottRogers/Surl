namespace Surl.Protocol.Http;

/// <summary>The instance's book of event streams, resume after a Last-Event-ID, and appended events (ADR-0220 decisions 4 and 5).</summary>
[TestClass]
public sealed class ServerSentEventStreamsTests
{
    public TestContext TestContext { get; set; } = null!;

    private static ServerSentEventFile FileOf(string text) => ServerSentEventFile.Parse(text);

    [TestMethod]
    public void Add_AValidPath_IsFoundAndListed()
    {
        var streams = new ServerSentEventStreams();

        var added = streams.Add("/events", FileOf("retry: 100\n\ndata: a\n\n"), true);

        Assert.IsTrue(streams.TryGet("/events", out var found));
        Assert.AreSame(added, found);
        Assert.AreSame(added, streams.Streams.Single());
        Assert.AreEqual("/events", added.Path);
        Assert.IsTrue(added.Open);
        Assert.AreEqual(100, added.RetryMilliseconds);
        Assert.IsFalse(streams.TryGet("/other", out _));
    }

    [TestMethod]
    public void Add_BadPathDuplicateOrTooMany_IsRefused()
    {
        var streams = new ServerSentEventStreams();
        streams.Add("/a", FileOf(string.Empty), false);

        foreach (var path in new[] { "events", "/a/*", "/a?x", "/a#b", "/a b", "/a\tb", "/a" })
        {
            Assert.ThrowsExactly<ArgumentException>(() => streams.Add(path, FileOf(string.Empty), false));
        }

        for (var number = 1; number < ServerSentEventStreams.MaxStreams; number++)
        {
            streams.Add($"/s{number}", FileOf(string.Empty), false);
        }

        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/one-too-many", FileOf(string.Empty), false));
        Assert.ThrowsExactly<ArgumentNullException>(() => streams.Add(null!, FileOf(string.Empty), false));
        Assert.ThrowsExactly<ArgumentNullException>(() => streams.Add("/x", null!, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => streams.TryGet(null!, out _));
    }

    [TestMethod]
    public void ResumeIndex_AKnownId_IsAfterTheNewestEventWithIt()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf("id: 1\ndata: a\n\n: note\n\nid: 2\ndata: b\n\n: tail\n\nid: 1\ndata: c\n\n: end\n\n"), false);

        Assert.AreEqual(5, stream.ResumeIndex("1"));
        Assert.AreEqual(3, stream.ResumeIndex("2"));
    }

    [TestMethod]
    public void ResumeIndex_UnknownEmptyOrAbsentId_RestartsFromTheFirstItem()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf("id: 1\ndata: a\n\nid:\ndata: b\n\n"), false);

        Assert.AreEqual(0, stream.ResumeIndex("99"));
        Assert.AreEqual(0, stream.ResumeIndex(string.Empty));
        Assert.AreEqual(0, stream.ResumeIndex(null));
    }

    [TestMethod]
    public void ResumeIndex_TheLastEventsId_LeavesNothingToSend()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf("id: 1\ndata: a\n\nid: 2\ndata: b\n\n"), false);

        Assert.AreEqual(stream.Items.Count, stream.ResumeIndex("2"));
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public async Task WaitForItemAsync_AnEventAppendedWhileTheReaderWaits_IsDeliveredToIt()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf("data: a\n\n"), true);
        var first = await stream.WaitForItemAsync(0, TestContext.CancellationToken);

        var waiting = stream.WaitForItemAsync(1, TestContext.CancellationToken).AsTask();
        var other = stream.WaitForItemAsync(1, TestContext.CancellationToken).AsTask();
        Assert.IsFalse(waiting.IsCompleted);
        stream.Append(ServerSentEvent.CreateEvent("b", "2"));

        Assert.AreEqual("a", first!.Data);
        Assert.AreEqual("b", (await waiting)!.Data);
        Assert.AreEqual("2", (await other)!.Id);
        Assert.HasCount(2, stream.Items);
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public async Task WaitForItemAsync_AFiniteStreamPastItsItems_ReturnsNullAtOnce()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf("data: a\n\n"), false);

        Assert.IsNull(await stream.WaitForItemAsync(1, TestContext.CancellationToken));
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public async Task End_AnOpenStream_FinishesTheWaitingReaderAndRefusesAppends()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf(string.Empty), true);
        var waiting = stream.WaitForItemAsync(0, TestContext.CancellationToken).AsTask();

        Assert.IsFalse(stream.Ended);
        stream.End();

        Assert.IsNull(await waiting);
        Assert.IsTrue(stream.Ended);
        Assert.ThrowsExactly<InvalidOperationException>(() => stream.Append(ServerSentEvent.CreateComment("late")));
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public async Task WaitForItemAsync_Cancelled_Throws()
    {
        var stream = new ServerSentEventStreams().Add("/e", FileOf(string.Empty), true);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var waiting = stream.WaitForItemAsync(0, cancellation.Token).AsTask();

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await waiting);
    }

    [TestMethod]
    public void Append_PastTheMostItemsOrNull_IsRefused()
    {
        var full = Enumerable.Repeat(ServerSentEvent.CreateComment("c"), ServerSentEventFile.MaxItems);
        var stream = new ServerSentEventStreams().Add("/e", new ServerSentEventFile(full, null), true);

        Assert.ThrowsExactly<InvalidOperationException>(() => stream.Append(ServerSentEvent.CreateComment("one more")));
        Assert.ThrowsExactly<ArgumentNullException>(() => stream.Append(null!));
    }

    [TestMethod]
    public void Add_PaceAndKeepAlive_AreKeptWhenInRangeAndRefusedWhenNot()
    {
        var streams = new ServerSentEventStreams();

        var stream = streams.Add("/e", FileOf(string.Empty), true, ServerSentEventStreams.MaxPaceMilliseconds, ServerSentEventStreams.MinKeepAliveMilliseconds);

        Assert.AreEqual(60_000, stream.PaceMilliseconds);
        Assert.AreEqual(100, stream.KeepAliveMilliseconds);
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/a", FileOf(string.Empty), true, -1));
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/b", FileOf(string.Empty), true, 60_001));
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/c", FileOf(string.Empty), true, 0, 99));
        Assert.ThrowsExactly<ArgumentException>(() => streams.Add("/d", FileOf(string.Empty), true, 0, 3_600_001));
        var withRetry = streams.Add("/f", FileOf("retry: 7\n\ndata: a\n\n"), false);
        Assert.AreEqual(0, withRetry.PaceMilliseconds);
        Assert.AreEqual("retry: 7\n\n", withRetry.RetryHeadText());
        Assert.AreEqual(string.Empty, stream.RetryHeadText());
    }

    [TestMethod]
    public void TryEnterReader_PastTheLimit_IsRefusedAndAPlaceDisposedOrOfAnEndedExchangeIsGivenBackOnce()
    {
        var streams = new ServerSentEventStreams();
        using var ended = new CancellationTokenSource();
        var places = Enumerable.Range(0, ServerSentEventStreams.MaxReaders).Select(_ => streams.TryEnterReader(ended.Token)!).ToList();

        Assert.IsNull(streams.TryEnterReader(CancellationToken.None));
        Assert.AreEqual(ServerSentEventStreams.MaxReaders, streams.ReaderCount);
        places[0].Dispose();
        places[0].Dispose();
        Assert.AreEqual(ServerSentEventStreams.MaxReaders - 1, streams.ReaderCount);
        ended.Cancel();
        Assert.AreEqual(0, streams.ReaderCount);
        Assert.IsNotNull(streams.TryEnterReader(new CancellationToken(canceled: true)));
        Assert.AreEqual(0, streams.ReaderCount);
    }
}
