using System.Text;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The Long Polling transport's polls (TransportProtocols.md "Long Polling"; ADR-0119, decision 2,
/// amendment 1) and its bound on the records no poll has taken (amendment 3).
/// </summary>
[TestClass]
public sealed class SignalRLongPollingTransportTests
{
    private const int MaxBytes = (int)SignalRHubSession.MaxUnsentBytes;

    private readonly ManualTimeProvider clock = new();

    [TestMethod]
    public async Task PollAsync_RecordsWaiting_AnswersThemTogether()
    {
        using var transport = NewTransport();
        await transport.TryWriteRecordAsync([1, 2], false, CancellationToken.None);
        await transport.TryWriteRecordAsync([3], false, CancellationToken.None);

        var result = await transport.PollAsync(CancellationToken.None);

        Assert.AreEqual(200, result.Status);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.Body);
    }

    [TestMethod]
    public async Task PollAsync_RecordSentWhileWaiting_AnswersIt()
    {
        using var transport = NewTransport();
        var poll = transport.PollAsync(CancellationToken.None);

        await transport.TryWriteRecordAsync([9], false, CancellationToken.None);

        var result = await poll;
        Assert.AreEqual(200, result.Status);
        CollectionAssert.AreEqual(new byte[] { 9 }, result.Body);
    }

    [TestMethod]
    public async Task PollAsync_NothingSentWithinThePollTimeout_AnswersOkWithNoContent()
    {
        using var transport = NewTransport();
        var poll = transport.PollAsync(CancellationToken.None);

        await clock.AdvanceWhenWaitingAsync(SignalRLongPollingTransport.PollTimeout);

        var result = await poll;
        Assert.AreEqual(200, result.Status);
        Assert.IsEmpty(result.Body);
    }

    [TestMethod]
    public async Task PollAsync_ANewerPollArrives_CompletesTheOlderOneWithNoContent()
    {
        using var transport = NewTransport();
        var older = transport.PollAsync(CancellationToken.None);

        var newer = transport.PollAsync(CancellationToken.None);

        var superseded = await older;
        Assert.AreEqual(204, superseded.Status);
        Assert.IsEmpty(superseded.Body);
        Assert.IsFalse(newer.IsCompleted);
        await transport.TryWriteRecordAsync([5], false, CancellationToken.None);
        CollectionAssert.AreEqual(new byte[] { 5 }, (await newer).Body);
    }

    [TestMethod]
    public async Task PollAsync_RequestGoesAway_ThrowsAndLeavesNoPollWaiting()
    {
        using var transport = NewTransport();
        using var cancellation = new CancellationTokenSource();
        var poll = transport.PollAsync(cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => poll);
        await transport.TryWriteRecordAsync([4], false, CancellationToken.None);
        CollectionAssert.AreEqual(new byte[] { 4 }, (await transport.PollAsync(CancellationToken.None)).Body);
    }

    [TestMethod]
    public async Task Delete_WhileAPollWaits_CompletesItWithNoContentAndEndsThePosts()
    {
        var posts = new SignalRPostedPayloads();
        using var transport = new SignalRLongPollingTransport(posts, clock);
        await transport.TryWriteRecordAsync([1], false, CancellationToken.None);
        await transport.PollAsync(CancellationToken.None);
        var poll = transport.PollAsync(CancellationToken.None);

        transport.Delete();

        Assert.AreEqual(204, (await poll).Status);
        Assert.AreEqual(204, (await transport.PollAsync(CancellationToken.None)).Status);
        Assert.IsNotNull((await posts.ReadAsync(CancellationToken.None)).End);
    }

    [TestMethod]
    public async Task Delete_RecordsStillWaiting_DropsThem()
    {
        using var transport = NewTransport();
        await transport.TryWriteRecordAsync([1], false, CancellationToken.None);

        transport.Delete();

        Assert.AreEqual(204, (await transport.PollAsync(CancellationToken.None)).Status);
    }

    [TestMethod]
    public async Task WriteEndAsync_WithAHubClose_AnswersItThenNoContent()
    {
        var posts = new SignalRPostedPayloads();
        using var transport = new SignalRLongPollingTransport(posts, clock);
        var poll = transport.PollAsync(CancellationToken.None);

        await transport.WriteEndAsync(SignalRSessionEnd.HubProtocolError("a test"), [7, 7], false, CancellationToken.None, CancellationToken.None);

        CollectionAssert.AreEqual(new byte[] { 7, 7 }, (await poll).Body);
        Assert.AreEqual(204, (await transport.PollAsync(CancellationToken.None)).Status);
        Assert.IsNotNull((await posts.ReadAsync(CancellationToken.None)).End);
    }

    [TestMethod]
    public async Task WriteEndAsync_WithoutAHubClose_AnswersNoContent()
    {
        using var transport = NewTransport();

        await transport.WriteEndAsync(SignalRSessionEnd.Silent("a test"), null, false, CancellationToken.None, CancellationToken.None);

        Assert.AreEqual(204, (await transport.PollAsync(CancellationToken.None)).Status);
    }

    [TestMethod]
    public async Task WriteEndAsync_AtALimitWithAHubClose_MarksTheAnswerCarryingIt()
    {
        using var transport = NewTransport();

        await transport.WriteEndAsync(SignalRSessionEnd.HubProtocolError("a test").AtLimit(), [7], false, CancellationToken.None, CancellationToken.None);

        Assert.IsTrue((await transport.PollAsync(CancellationToken.None)).CarriesLimitClose);
        var after = await transport.PollAsync(CancellationToken.None);
        Assert.AreEqual(204, after.Status);
        Assert.IsFalse(after.CarriesLimitClose);
    }

    [TestMethod]
    public void CarriesBinary_IsTrue()
    {
        using var transport = NewTransport();

        Assert.IsTrue(transport.CarriesBinary);
    }

    [TestMethod]
    public async Task TryWriteRecordAsync_UntakenRecordsFillingTheBound_AreQueuedAndTheNextByteIsRefused()
    {
        using var transport = NewTransport();
        Assert.IsTrue(await WriteAsync(transport, MaxBytes - 1));
        Assert.IsTrue(await WriteAsync(transport, 1));

        Assert.IsFalse(await WriteAsync(transport, 1));

        Assert.HasCount(MaxBytes, (await transport.PollAsync(CancellationToken.None)).Body);
    }

    [TestMethod]
    public async Task TryWriteRecordAsync_AfterARefusal_RefusesEveryLaterRecord()
    {
        using var transport = NewTransport();
        Assert.IsTrue(await WriteAsync(transport, 2));
        Assert.IsFalse(await WriteAsync(transport, MaxBytes));

        Assert.IsFalse(await WriteAsync(transport, 1));

        Assert.HasCount(2, (await transport.PollAsync(CancellationToken.None)).Body);
        Assert.IsFalse(await WriteAsync(transport, 1));
    }

    [TestMethod]
    public async Task TryWriteRecordAsync_AfterAPollTookTheRecords_CountsFromNothingAgain()
    {
        using var transport = NewTransport();
        Assert.IsTrue(await WriteAsync(transport, MaxBytes));
        await transport.PollAsync(CancellationToken.None);

        Assert.IsTrue(await WriteAsync(transport, MaxBytes));
    }

    [TestMethod]
    public async Task TryWriteRecordAsync_APollWaitingForARecordPastTheBound_GetsItAndTheNextIsCountedFromNothing()
    {
        using var transport = NewTransport();
        var poll = transport.PollAsync(CancellationToken.None);

        Assert.IsTrue(await WriteAsync(transport, MaxBytes + 1));

        Assert.HasCount(MaxBytes + 1, (await poll).Body);
        Assert.IsTrue(await WriteAsync(transport, MaxBytes));
        Assert.IsFalse(await WriteAsync(transport, 1));
    }

    // True whether or not the waiting poll has taken the long record by the time of the second write.
    [TestMethod]
    public async Task TryWriteRecordAsync_ARecordSentRightAfterTheOneAWaitingPollGets_IsNotCountedWithIt()
    {
        using var transport = NewTransport();
        var poll = transport.PollAsync(CancellationToken.None);
        await WriteAsync(transport, MaxBytes + 1);

        var isQueued = await WriteAsync(transport, 1);

        Assert.IsTrue(isQueued);
        await poll;
    }

    [TestMethod]
    public async Task TryWriteRecordAsync_NoPollWaitingForARecordPastTheBound_RefusesIt()
    {
        using var transport = NewTransport();

        Assert.IsFalse(await WriteAsync(transport, MaxBytes + 1));
    }

    [TestMethod]
    public async Task WriteEndAsync_AfterTheBoundIsFull_QueuesTheHubCloseOnTopOfIt()
    {
        using var transport = NewTransport();
        await WriteAsync(transport, MaxBytes);
        Assert.IsFalse(await WriteAsync(transport, 1));

        await transport.WriteEndAsync(SignalRSessionEnd.HubProtocolError("a test").AtLimit(), [7], false, CancellationToken.None, CancellationToken.None);

        var result = await transport.PollAsync(CancellationToken.None);
        Assert.HasCount(MaxBytes + 1, result.Body);
        Assert.IsTrue(result.CarriesLimitClose);
    }

    [TestMethod]
    public async Task RunAsync_SessionWhosePostsAreNeverPolled_EndsAsASlowConsumerAtALimit()
    {
        var harness = new SignalRServerHarness();
        var posts = new SignalRPostedPayloads();
        var transport = new SignalRLongPollingTransport(posts, harness.Clock);
        var context = harness.Context();
        using var session = new SignalRHubSession(transport, context, new SignalRInvocationFaults(context, "/chat", null), harness.Connections);
        var running = session.RunAsync();
        await posts.Post(Encoding.UTF8.GetBytes(SignalRHubClient.HandshakeRequest))!;
        var echo = Encoding.UTF8.GetBytes(
            "{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",\"arguments\":[\"" + new string('a', MaxBytes / 2) + "\"]}\u001e");
        await posts.Post(echo)!;

        await posts.Post(echo)!;

        var end = await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsTrue(end.IsAtLimit);
        Assert.AreEqual(SignalRSessionEnd.ProtocolErrorText, end.HubCloseMessage!.Error);
        var result = await transport.PollAsync(CancellationToken.None);
        Assert.IsTrue(result.CarriesLimitClose);
        Assert.EndsWith("{\"type\":7,\"error\":\"Connection closed with an error.\"}\u001e", Encoding.UTF8.GetString(result.Body));
        Assert.IsLessThan(MaxBytes, result.Body.Length);
    }

    private static Task<bool> WriteAsync(SignalRLongPollingTransport transport, int length) =>
        transport.TryWriteRecordAsync(new byte[length], false, CancellationToken.None);

    private SignalRLongPollingTransport NewTransport() => new(new SignalRPostedPayloads(), clock);
}
