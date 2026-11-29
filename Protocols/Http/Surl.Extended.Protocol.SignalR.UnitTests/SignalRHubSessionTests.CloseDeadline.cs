using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The one-second write deadline of a WebSocket session ended for a limit, and of the farewell
/// (ADR-0006, section 5 and amendment 3): it runs on the exchange's clock from the violation, covers
/// what is queued ahead of the end, the hub Close, the WebSocket Close and the completion of writes,
/// and no linger follows a missed one.
/// </summary>
public sealed partial class SignalRHubSessionTests
{
    private const string DeadlineMissedNote = "The WebSocket Close and the completion of writes did not finish within the limit's 1-second write deadline; the connection is closed without waiting for them.";

    private const string FarewellMissedNote = "The farewell was not written within its 1-second deadline, or shutdown cut it short; the connection is closed without it.";

    private static readonly TimeSpan AlmostOneSecond = TimeSpan.FromMilliseconds(999);

    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);

    public enum OversizeMessage
    {
        Frame,
        Fragments,
        HubRecord,
    }

    [TestMethod]
    [DataRow(OversizeMessage.Frame)]
    [DataRow(OversizeMessage.Fragments)]
    [DataRow(OversizeMessage.HubRecord)]
    public async Task RunAsync_MessagePastMaxMessageAndWriteNeverCompletes_EndsOneSecondLater(OversizeMessage oversize)
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context(SmallMessageLimits()));
        client.Connection.HoldWrites(ignoresCancellation: true);

        SendOversize(client, oversize);

        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), DeadlineMissedNote);
    }

    [TestMethod]
    public async Task RunAsync_NoHandshakeAndWriteNeverCompletes_EndsOneSecondAfterTheHeadTimeout()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness, completesHandshake: false);
        client.Connection.HoldWrites(ignoresCancellation: true);

        await harness.Clock.AdvanceWhenWaitingAsync(ExchangeLimits.Default.HeadTimeout);

        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), DeadlineMissedNote);
    }

    [TestMethod]
    public async Task RunAsync_ClientTimeoutAndWriteNeverCompletes_EndsOneSecondAfterIt()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness);
        await harness.Clock.AdvanceWhenWaitingAsync(FifteenSeconds);
        await client.WaitForRecordsAsync(2);
        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + FifteenSeconds);
        client.Connection.HoldWrites(ignoresCancellation: true);

        harness.Clock.Advance(FifteenSeconds);

        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), DeadlineMissedNote);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the queued write gives up when cancelled")]
    [DataRow(true, DisplayName = "the queued write never completes")]
    public async Task RunAsync_SlowConsumerWithAStalledWriteQueuedAhead_EndsOneSecondAfterTheViolation(bool ignoresCancellation)
    {
        var harness = new SignalRServerHarness();
        var caller = await SignalRHubClient.ConnectAsync(harness);
        var slow = await SignalRHubClient.ConnectAsync(harness);
        slow.Connection.HoldWrites(ignoresCancellation);
        var violatedAt = harness.Clock.GetUtcNow();

        var broadcasts = SendBroadcastsPastTheUnsentCap(caller);
        await caller.WaitForRecordsAsync(1 + (2 * broadcasts));

        // The first broadcast's write was held; the close's own write may have been held after it.
        Assert.IsGreaterThanOrEqualTo(1, slow.Connection.HeldWriteCount);
        await AssertEndsAtTheDeadlineAsync(harness, slow, violatedAt, DeadlineMissedNote);
        CollectionAssert.AreEqual(new[] { SignalRHubClient.HandshakeResponse }, slow.Records());
        await caller.EndAsync();
    }

    [TestMethod]
    public async Task RunAsync_ReconnectBufferPastItsBoundAndCompletionNeverCompletes_EndsOneSecondLater()
    {
        var harness = new SignalRServerHarness();
        var negotiated = harness.Connections.Negotiate(string.Empty, true, TimeSpan.FromSeconds(30), new UnitTestIdentifierRandom(1), isStateful: true)!;
        var client = await SignalRHubClient.ConnectAsync(harness, target: "/chat?id=" + Uri.EscapeDataString(negotiated.UpgradeId));
        var argument = "\"" + new string('a', 60000) + "\"";
        client.Connection.HoldCompletion();

        client.SendRecords("{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",\"arguments\":[" + argument + "]}");
        client.SendRecords("{\"type\":1,\"invocationId\":\"2\",\"target\":\"Echo\",\"arguments\":[" + argument + "]}");

        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), DeadlineMissedNote);
    }

    [TestMethod]
    public async Task RunAsync_LimitCloseWhoseCompletionNeverCompletes_EndsAtTheDeadlineWithoutLingering()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context(SmallMessageLimits()));
        client.Connection.HoldCompletion();

        SendOversize(client, OversizeMessage.Frame);

        // The client never closes its side and the clock stops at the deadline: a linger would still be reading.
        Assert.AreEqual(1009, await client.WaitForCloseCodeAsync());
        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), DeadlineMissedNote);
        Assert.IsFalse(harness.Log.Notes.Any(note => note.Contains("linger", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunAsync_LimitCloseWrittenInTime_LingersForTheClientsClose()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context(SmallMessageLimits()));

        SendOversize(client, OversizeMessage.Frame);

        Assert.AreEqual(1009, await client.WaitForCloseCodeAsync());
        await client.Connection.WaitForCompletionOfWritesAsync();

        // Only the lingering close still reads, and its own time limit ends it.
        await client.Connection.SendAndWaitUntilTakenAsync("more"u8.ToArray());
        Assert.IsFalse(client.Serving.IsCompleted);
        harness.Clock.Advance(Surl.WebSocket.WebSocketLingeringClose.MaxLingerTime);
        await client.Serving.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("Stopped reading what the client still sent at the 1-second lingering close.", harness.Log.Notes);
        Assert.DoesNotContain(DeadlineMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task RunAsync_ClientTimeoutWhileADelayFaultHoldsAnInvocation_EndsTheHoldAndWritesTheTimeoutClose()
    {
        var harness = new SignalRServerHarness();
        var delay = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 40000 };
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context() with { Faults = new ScriptedFaultPlan(delay) });
        client.SendRecords("{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",\"arguments\":[1]}");
        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + TimeSpan.FromSeconds(40));
        await harness.Clock.AdvanceWhenWaitingAsync(FifteenSeconds);
        await client.WaitForRecordsAsync(2);

        await harness.Clock.AdvanceWhenWaitingAsync(FifteenSeconds);

        Assert.AreEqual(1000, await client.WaitForCloseCodeAsync());
        Assert.AreEqual("{\"type\":7,\"error\":\"Server timeout elapsed without receiving a message from the client.\"}\u001e", client.Records()[^1]);
        await client.EndAsync();
        Assert.DoesNotContain(DeadlineMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task RunAsync_ExchangeCancelledWhileALimitCloseStalls_IsCancelledWithoutTheDeadlineNote()
    {
        var harness = new SignalRServerHarness();
        using var cancellation = new CancellationTokenSource();
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context(SmallMessageLimits(), cancellation.Token));
        client.Connection.HoldWrites();
        SendOversize(client, OversizeMessage.Frame);
        await client.Connection.WaitForAHeldWriteAsync();

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.Serving.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.DoesNotContain(DeadlineMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task RunAsync_CloseForNoLimitStalledPastOneSecond_StillWaitsForTheWrite()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness);
        client.Connection.HoldWrites();
        client.SendRecords("not a message");
        await client.Connection.WaitForAHeldWriteAsync();

        harness.Clock.Advance(SignalRHubSession.EndWriteDeadline);

        Assert.IsFalse(client.Serving.IsCompleted);
        client.Connection.ReleaseWrites();
        Assert.AreEqual(1002, await client.WaitForCloseCodeAsync());
        await client.EndAsync();
        Assert.DoesNotContain(DeadlineMissedNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task RunAsync_FarewellWhoseCompletionNeverCompletes_EndsAtItsDeadlineWithoutLingering()
    {
        var harness = new SignalRServerHarness();
        using var cancellation = new CancellationTokenSource();
        var client = await SignalRHubClient.ConnectAsync(harness, harness.Context(cancellationToken: cancellation.Token));
        client.Connection.HoldCompletion();

        await cancellation.CancelAsync();

        Assert.AreEqual(1001, await client.WaitForCloseCodeAsync());
        await AssertEndsAtTheDeadlineAsync(harness, client, harness.Clock.GetUtcNow(), FarewellMissedNote);
    }

    [TestMethod]
    public async Task RunAsync_ClientGoneReadAfterTheFarewellWasDecided_KeepsTheFarewell()
    {
        var harness = new SignalRServerHarness();
        var connection = new UnitTestDuplexConnection();
        var context = harness.Context(cancellationToken: new CancellationToken(canceled: true));
        using var session = new SignalRHubSession(
            new SignalRWebSocketTransport(connection, new HttpMessage.HttpConnectionReader(connection, 8192), context), context, new SignalRInvocationFaults(context, "/chat", null), harness.Connections);
        connection.HalfClose();

        // The farewell is decided as the session starts, before the read loop finds the client gone.
        var end = await session.RunAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.IsTrue(end.IsFarewell);
        Assert.Contains("SignalR connection ended: the exchange was cancelled, at shutdown or at a limit.", harness.Log.Notes);
    }

    [TestMethod]
    public async Task RunAsync_ASecondEndDecided_KeepsTheFirstAndItsDeadline()
    {
        var harness = new SignalRServerHarness();
        var connection = new UnitTestDuplexConnection();
        var context = harness.Context();
        using var session = new SignalRHubSession(
            new SignalRWebSocketTransport(connection, new HttpMessage.HttpConnectionReader(connection, 8192), context), context, new SignalRInvocationFaults(context, "/chat", null), harness.Connections);
        var argument = "\"" + new string('a', (int)SignalRHubSession.MaxUnsentBytes) + "\"";
        var tooMuch = new HubInvocation(false, null, "Broadcast", [new HubJsonValue(System.Text.Encoding.UTF8.GetBytes(argument))], []);
        connection.HoldWrites();

        session.ReceiveBroadcast(tooMuch);
        harness.Clock.Advance(AlmostOneSecond);
        session.ReceiveBroadcast(tooMuch);
        connection.HalfClose();
        var running = session.RunAsync();
        harness.Clock.Advance(OneMillisecond);
        var end = await running.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.AreEqual(SignalRSessionEnd.PolicyViolation, end.CloseCode);
        Assert.Contains(DeadlineMissedNote, harness.Log.Notes);
    }

    private static void SendOversize(SignalRHubClient client, OversizeMessage oversize)
    {
        switch (oversize)
        {
            case OversizeMessage.Frame:
                client.Connection.Send(SignalRHubClient.ClientFrame(0x81, new byte[100]));
                break;
            case OversizeMessage.Fragments:
                client.Connection.Send(SignalRHubClient.ClientFrame(0x01, new byte[40]));
                client.Connection.Send(SignalRHubClient.ClientFrame(0x80, new byte[40]));
                break;
            default:
                client.SendText("{\"type\":6}\u001e{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",");
                client.SendText("\"arguments\":[\"and a good deal more\"]}\u001e");
                break;
        }
    }

    // One more 40000-byte broadcast than the unsent cap holds.
    private static int SendBroadcastsPastTheUnsentCap(SignalRHubClient caller)
    {
        var argument = "\"" + new string('a', 40000) + "\"";
        var broadcasts = (int)(SignalRHubSession.MaxUnsentBytes / 40000) + 1;
        for (var index = 0; index < broadcasts; index++)
        {
            caller.SendRecords("{\"type\":1,\"invocationId\":\"" + index + "\",\"target\":\"Broadcast\",\"arguments\":[" + argument + "]}");
        }

        return broadcasts;
    }

    // Still serving 999 ms after the violation; ended, without an abort and with the note, 1 ms later.
    private static async Task AssertEndsAtTheDeadlineAsync(SignalRServerHarness harness, SignalRHubClient client, DateTimeOffset violatedAt, string note)
    {
        await harness.Clock.WaitForTimerDueAtAsync(violatedAt + TimeSpan.FromSeconds(1));
        harness.Clock.Advance(AlmostOneSecond);
        Assert.IsFalse(client.Serving.IsCompleted);

        harness.Clock.Advance(OneMillisecond);

        await client.Serving.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsFalse(client.Connection.Aborted);
        Assert.Contains(note, harness.Log.Notes);
    }
}
