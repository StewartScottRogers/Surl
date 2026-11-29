using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SocketIo;

/// <summary>
/// The upgrade of a polling session to a WebSocket, driven with packets written from EIO "Upgrade"
/// (ADR-0120, decision 2, and amendment 2), and the write deadline of a limit's WebSocket Close
/// (ADR-0006, section 5 and amendment 3).
/// </summary>
[TestClass]
public sealed class SocketIoWebSocketTransportTests
{
    private const string TokenPayload = SocketIoPollingClient.TokenPayload;

    private const string Code3 = "{\"code\":3,\"message\":\"Bad request\"}";

    private const string BinaryEvent = "451-[\"baz\",{\"_placeholder\":true,\"num\":0}]";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    // ADR-0006 section 5's one second, written out here so a change to it fails these tests.
    private static readonly TimeSpan CloseDeadline = TimeSpan.FromSeconds(1);

    [TestMethod]
    [DataRow(false, DisplayName = "one frame past --max-message")]
    [DataRow(true, DisplayName = "fragments past --max-message together")]
    public async Task ServeAsync_OversizeMessageWithWritesHeld_GivesUpOnTheCloseAfterOneSecond(bool isFragmented)
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness, SmallMessageContext(harness));
        client.Connection.HoldWrites();

        SendOversizeMessage(client, isFragmented);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.IsFalse(client.Connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_AttachmentsPastMaxMessageWithWritesHeld_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness(allowsAnonymous: true);
        var client = await SocketIoClient.ConnectAsync(harness, SmallMessageContext(harness));
        client.SendText("40");
        await client.WaitForMessagesAsync(2);
        client.Connection.HoldWrites();

        client.SendText(BinaryEvent);
        client.SendBinary(new byte[30]);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
    }

    [TestMethod]
    public async Task ServeAsync_OversizeMessageBehindAStalledWrite_GivesUpOnThatWriteAndTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness(allowsAnonymous: true);
        var client = await SocketIoClient.ConnectAsync(harness, SmallMessageContext(harness));
        client.SendText("40");
        await client.WaitForMessagesAsync(2);
        client.Connection.HoldWrites();
        client.SendText("42[\"queued\"]");
        await client.Connection.WaitForHeldWriteAsync();

        SendOversizeMessage(client, isFragmented: false);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.HasCount(2, client.Messages());
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_OversizeMessageWithWritesHeld_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId, SmallMessageContext(harness));
        webSocket.Connection.HoldWrites();

        SendOversizeMessage(webSocket, isFragmented: false);

        await AssertEndsAtTheWriteDeadlineAsync(harness, webSocket);
        Assert.IsFalse(webSocket.Connection.WritesCompleted);
        Assert.AreEqual(1, harness.Sessions.Count);
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_PollingBodyPastMaxPayloadAfterTheUpgrade_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var post = new UnitTestDuplexConnection();
        post.Send(System.Text.Encoding.ASCII.GetBytes($"POST {polling.Target} HTTP/1.1\r\nHost: h\r\nExpect: 100-continue\r\nTransfer-Encoding: chunked\r\n\r\n"));
        var postServing = harness.Server.ServeAsync(post, SmallMessageContext(harness));
        // 100 Continue: the post is begun on polling and its body is being read.
        await post.WaitForWrittenAsync(bytes => bytes.Length > 0);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        webSocket.SendText("2probe");
        webSocket.SendText("5");
        webSocket.SendText("40" + TokenPayload);
        await webSocket.WaitForMessagesAsync(2);
        webSocket.Connection.HoldWrites();

        post.Send(System.Text.Encoding.ASCII.GetBytes("c8\r\n" + new string('x', 200) + "\r\n0\r\n\r\n"));
        post.HalfClose();
        await postServing.WaitAsync(WaitLimit);
        await webSocket.Connection.WaitForHeldWriteAsync();

        Assert.Contains("HTTP/1.1 413 Content Too Large\r\n", System.Text.Encoding.ASCII.GetString(post.WrittenBytes));
        await AssertEndsAtTheWriteDeadlineAsync(harness, webSocket);
        Assert.IsFalse(webSocket.Connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_SlowConsumerWithAStalledWriteQueuedAhead_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectNamespaceAsync(harness, "/", TokenPayload);
        // Two echoes of this are past the 1048576 bytes a session may have unsent.
        var largeEvent = "42[\"" + new string('x', 600000) + "\"]";
        client.Connection.HoldWrites();
        client.SendText(largeEvent);
        await client.Connection.WaitForHeldWriteAsync();

        client.SendText(largeEvent);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.HasCount(2, client.Messages());
        Assert.ContainsSingle(note => note.StartsWith("Frames dropped: ", StringComparison.Ordinal), harness.Log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_PingTimeoutWithThePingStalled_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectNamespaceAsync(harness, "/", TokenPayload);
        client.Connection.HoldWrites();
        await harness.Clock.AdvanceWhenWaitingAsync(SocketIoSession.PingInterval);
        await client.Connection.WaitForHeldWriteAsync();

        await harness.Clock.AdvanceWhenWaitingAsync(SocketIoSession.PingTimeout);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.IsFalse(client.Connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_ConnectTimeoutWithWritesHeld_GivesUpOnTheCloseAfterOneSecond()
    {
        var harness = new SocketIoServerHarness();
        var headTimeout = TimeSpan.FromSeconds(5);
        var client = await SocketIoClient.ConnectAsync(harness, HeadTimeoutContext(harness, headTimeout));
        client.Connection.HoldWrites();

        await harness.Clock.AdvanceWhenWaitingAsync(headTimeout);

        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.IsFalse(client.Connection.WritesCompleted);
    }

    [TestMethod]
    [DataRow("hello", DisplayName = "an event held")]
    [DataRow("connect", DisplayName = "a CONNECT held")]
    public async Task ServeAsync_PingTimeoutWhileAFaultHoldsAPacket_EndsTheHoldAndWritesTheClose(string command)
    {
        var harness = new SocketIoServerHarness();
        var hold = TimeSpan.FromMinutes(10);
        var rule = new FaultRule("f1", FaultKind.Delay) { Scheme = "socketio", Command = command, DelayMilliseconds = (int)hold.TotalMilliseconds };
        var context = HeadTimeoutContext(harness, Timeout.InfiniteTimeSpan) with { Faults = new ScriptedFaultPlan(rule) };
        var client = await SocketIoClient.ConnectAsync(harness, context);
        client.SendText("40" + TokenPayload);
        if (command == "hello")
        {
            await client.WaitForMessagesAsync(2);
            client.SendText("42[\"hello\"]");
        }

        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + hold);
        var answered = client.Messages();
        await harness.Clock.AdvanceWhenWaitingAsync(SocketIoSession.PingInterval);
        await client.WaitForMessagesAsync(answered.Length + 1);

        await harness.Clock.AdvanceWhenWaitingAsync(SocketIoSession.PingTimeout);

        Assert.AreEqual(1000, await client.WaitForCloseCodeAsync());
        await client.EndAsync();
        Assert.IsTrue(client.Connection.WritesCompleted);
        CollectionAssert.AreEqual(answered.Append("2").ToArray(), client.Messages());
        Assert.IsFalse(harness.Log.Notes.Any(IsMissedDeadlineNote));
    }

    [TestMethod]
    public async Task ServeAsync_OversizeMessageWithWriteCompletionHeld_GivesUpAfterOneSecondWithoutALinger()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness, SmallMessageContext(harness));
        client.Connection.HoldWriteCompletion();

        SendOversizeMessage(client, isFragmented: false);

        Assert.AreEqual(1009, await client.WaitForCloseCodeAsync());
        await AssertEndsAtTheWriteDeadlineAsync(harness, client);
        Assert.IsFalse(harness.Log.Notes.Any(note => note.Contains("lingering close", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_CancelledForALimitWithWriteCompletionHeld_CutsOffTheFarewellAtItsOwnSecond()
    {
        var harness = new SocketIoServerHarness();
        using var cancellation = new CancellationTokenSource();
        var client = await SocketIoClient.ConnectAsync(harness, harness.Context(cancellationToken: cancellation.Token));
        client.Connection.HoldWriteCompletion();

        await cancellation.CancelAsync();
        Assert.AreEqual(1001, await client.WaitForCloseCodeAsync());
        await harness.Clock.AdvanceWhenWaitingAsync(SocketIoSession.FarewellWriteDeadline);
        await client.Serving.WaitAsync(WaitLimit);

        Assert.IsFalse(client.Connection.IsAborted);
        Assert.ContainsSingle(note => note.Contains("farewell was not written", StringComparison.Ordinal), harness.Log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_CancelledForALimitWhileAStalledWriteStillUnwinds_WritesTheFarewellOnlyOnceItHas()
    {
        var harness = new SocketIoServerHarness(allowsAnonymous: true);
        using var cancellation = new CancellationTokenSource();
        var client = await SocketIoClient.ConnectAsync(harness, harness.Context(cancellationToken: cancellation.Token));
        client.SendText("40");
        await client.WaitForMessagesAsync(2);
        client.Connection.HoldWrites();
        var unwound = client.Connection.DelayCancelledWrites();
        client.SendText("42[\"stalled\"]");
        await client.Connection.WaitForHeldWriteAsync();

        await cancellation.CancelAsync();
        client.Connection.ReleaseWrites();
        // Real time for a farewell begun too early to show itself; a correct server writes nothing here.
        await Task.WhenAny(client.Serving, Task.Delay(TimeSpan.FromMilliseconds(100)));
        Assert.IsFalse(client.Serving.IsCompleted);
        Assert.HasCount(2, client.Messages());
        unwound.SetResult();

        Assert.AreEqual(1001, await client.WaitForCloseCodeAsync());
        await client.EndAsync();
        Assert.IsFalse(client.Connection.HasOverlappedWrites);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileALimitCloseIsStalled_EndsCancelledWithNoMissedDeadlineNote()
    {
        var harness = new SocketIoServerHarness();
        using var cancellation = new CancellationTokenSource();
        var client = await SocketIoClient.ConnectAsync(harness, SmallMessageContext(harness, cancellation.Token));
        client.Connection.HoldWrites();
        SendOversizeMessage(client, isFragmented: false);
        await client.Connection.WaitForHeldWriteAsync();

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.Serving.WaitAsync(WaitLimit));
        Assert.IsFalse(harness.Log.Notes.Any(IsMissedDeadlineNote));
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolErrorWithWritesHeld_HasNoWriteDeadline()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness);
        client.Connection.HoldWrites();
        client.SendText("9");
        await client.Connection.WaitForHeldWriteAsync();

        harness.Clock.Advance(CloseDeadline);

        Assert.IsFalse(client.Serving.IsCompleted);
        client.Connection.ReleaseWrites();
        Assert.AreEqual(1002, await client.WaitForCloseCodeAsync());
        await client.EndAsync();
        Assert.IsFalse(harness.Log.Notes.Any(IsMissedDeadlineNote));
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_TwoProbeThenFive_AnswersThreeProbeAndNoopsThePollsThenMovesTheSession()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var held = polling.GetAsync();
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);

        webSocket.SendText("2probe");

        Assert.AreEqual("3probe", (await webSocket.WaitForMessagesAsync(1))[0]);
        Assert.AreEqual("6", SocketIoPollingClient.Body(await held.WaitAsync(WaitLimit)));
        Assert.AreEqual("6", SocketIoPollingClient.Body(await polling.GetAsync()));
        webSocket.SendText("5");
        webSocket.SendText("40" + TokenPayload);
        Assert.StartsWith("40{\"sid\":\"", (await webSocket.WaitForMessagesAsync(2))[1]);
        Assert.EndsWith(Code3, await polling.GetAsync());
        Assert.EndsWith(Code3, await polling.PostAsync("6"));
        Assert.AreEqual(1, harness.Sessions.Count);
        await webSocket.EndAsync();
        await SocketIoPollingClient.WaitForSessionCountAsync(harness, 0);
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_PacketsQueuedDuringTheUpgrade_AreSentOverTheWebSocket()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        await polling.ConnectAsync();
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        webSocket.SendText("2probe");
        await webSocket.WaitForMessagesAsync(1);

        await polling.PostAsync("42[\"queued\"]");
        webSocket.SendText("5");

        Assert.AreEqual("42[\"queued\"]", (await webSocket.WaitForMessagesAsync(2))[1]);
        await webSocket.EndAsync();
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_WebSocketPingWhileProbing_IsAnsweredWithAPong()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);

        webSocket.Connection.Send(SocketIoClient.ClientFrame(0x89, [7]));

        var written = await webSocket.Connection.WaitForWrittenAsync(bytes => SocketIoClient.Frames(bytes).Count > 0);
        var pong = SocketIoClient.Frames(written)[0];
        Assert.AreEqual(0xA, pong.Opcode);
        CollectionAssert.AreEqual(new byte[] { 7 }, pong.Payload);
        await webSocket.EndAsync();
    }

    [TestMethod]
    [DataRow("5")]
    [DataRow("2")]
    [DataRow("4binary")]
    public async Task ProbeThenServeAsync_FirstPacketNotTwoProbe_ClosesTheWebSocketWithProtocolErrorAndKeepsPolling(string text)
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);

        if (text == "4binary")
        {
            webSocket.SendBinary([1]);
        }
        else
        {
            webSocket.SendText(text);
        }

        Assert.AreEqual(1002, await webSocket.WaitForCloseCodeAsync());
        await webSocket.EndAsync();
        Assert.StartsWith("40{\"sid\":\"", await polling.ConnectAsync());
        var again = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        again.SendText("2probe");
        Assert.AreEqual("3probe", (await again.WaitForMessagesAsync(1))[0]);
        await again.EndAsync();
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_PacketAfterThreeProbeNotFive_ClosesTheWebSocketAndPollsAreHeldAgain()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        webSocket.SendText("2probe");
        await webSocket.WaitForMessagesAsync(1);

        webSocket.SendText("2probe");

        Assert.AreEqual(1002, await webSocket.WaitForCloseCodeAsync());
        await webSocket.EndAsync();
        Assert.StartsWith("40{\"sid\":\"", await polling.ConnectAsync());
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_WebSocketCloseAfterThreeProbe_IsAnsweredWithANormalClose()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        webSocket.SendText("2probe");
        await webSocket.WaitForMessagesAsync(1);

        webSocket.Connection.Send(SocketIoClient.ClientFrame(0x88, [0x03, 0xE8]));

        Assert.AreEqual(1000, await webSocket.WaitForCloseCodeAsync());
        await webSocket.EndAsync();
        Assert.AreEqual(1, harness.Sessions.Count);
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_ClientGoneBeforeTwoProbe_WritesNothingAndKeepsTheSession()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        var written = webSocket.Connection.WrittenBytes.Length;

        await webSocket.EndAsync();

        Assert.AreEqual(written, webSocket.Connection.WrittenBytes.Length);
        Assert.AreEqual(1, harness.Sessions.Count);
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_ConnectionFailsWhileProbing_WritesNothing()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        var written = webSocket.Connection.WrittenBytes.Length;

        webSocket.Connection.FailNextRead(new IOException("reset"));
        await webSocket.Serving.WaitAsync(WaitLimit);

        Assert.AreEqual(written, webSocket.Connection.WrittenBytes.Length);
        Assert.IsTrue(harness.Log.Notes.Any(note => note.Contains("Upgrade abandoned: the connection failed", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ProbeThenServeAsync_SessionEndsWhileProbing_EndsTheWebSocketWithNothingWritten()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);
        var written = webSocket.Connection.WrittenBytes.Length;

        await polling.PostAsync("1");
        await webSocket.Serving.WaitAsync(WaitLimit);

        Assert.AreEqual(written, webSocket.Connection.WrittenBytes.Length);
        Assert.IsTrue(harness.Log.Notes.Any(note => note.Contains("ended during the upgrade", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task UpgradeAnswer_SessionAlreadyProbing_IsCode3()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);
        var webSocket = await SocketIoClient.ProbeAsync(harness, polling.SessionId);

        var response = await harness.SendRawAsync(SocketIoClient.UpgradeRequest(SocketIoClient.WebSocketTarget + "&sid=" + polling.SessionId));

        Assert.EndsWith("\r\n\r\n" + Code3, response);
        await webSocket.EndAsync();
    }

    [TestMethod]
    public async Task UpgradeAnswer_WebSocketSession_IsCode3AndSoAreItsPolls()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness);
        var sessionId = client.OpenPacket()[9..29];
        var target = SocketIoPollingClient.PollingTarget + "&sid=" + sessionId;

        var upgrade = await harness.SendRawAsync(SocketIoClient.UpgradeRequest(SocketIoClient.WebSocketTarget + "&sid=" + sessionId));
        var poll = await harness.SendAsync("GET", target);
        var post = await harness.SendRawAsync($"POST {target} HTTP/1.1\r\nHost: h\r\nContent-Length: 1\r\nConnection: close\r\n\r\n6");

        Assert.EndsWith("\r\n\r\n" + Code3, upgrade);
        Assert.EndsWith("\r\n\r\n" + Code3, poll);
        Assert.EndsWith("\r\n\r\n" + Code3, post);
        await client.EndAsync();
    }

    [TestMethod]
    public async Task UpgradeAnswer_WithSidButNotAnUpgrade_IsCode3()
    {
        var harness = new SocketIoServerHarness();
        var polling = await SocketIoPollingClient.OpenAsync(harness);

        var response = await harness.SendAsync("GET", SocketIoClient.WebSocketTarget + "&sid=" + polling.SessionId);

        Assert.EndsWith("\r\n\r\n" + Code3, response);
    }

    private static ExchangeContext SmallMessageContext(SocketIoServerHarness harness, CancellationToken cancellationToken = default) =>
        harness.Context(new ExchangeLimits(TimeSpan.FromSeconds(30), 102400, 8192, maxMessageBytes: 64, 104857600), cancellationToken);

    private static ExchangeContext HeadTimeoutContext(SocketIoServerHarness harness, TimeSpan headTimeout) =>
        harness.Context(ExchangeLimits.Default with { HeadTimeout = headTimeout });

    // A message past SmallMessageContext's 64 bytes: in one frame past the frame reader's limit, or
    // in two fragments, each within it.
    private static void SendOversizeMessage(SocketIoClient client, bool isFragmented)
    {
        if (isFragmented)
        {
            client.Connection.Send(SocketIoClient.ClientFrame(0x01, new byte[40]));
            client.Connection.Send(SocketIoClient.ClientFrame(0x80, new byte[40]));

            return;
        }

        client.SendText("42[\"" + new string('x', 200) + "\"]");
    }

    private static bool IsMissedDeadlineNote(string note) =>
        note.Contains("1-second write deadline", StringComparison.Ordinal);

    // The client never closes its side, so only the deadline, with no linger after it, can end the exchange.
    private static async Task AssertEndsAtTheWriteDeadlineAsync(SocketIoServerHarness harness, SocketIoClient client)
    {
        await harness.Clock.WaitForTimerDueAtAsync(harness.Clock.GetUtcNow() + CloseDeadline);
        harness.Clock.Advance(CloseDeadline - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(client.Serving.IsCompleted);
        Assert.IsFalse(harness.Log.Notes.Any(IsMissedDeadlineNote));

        harness.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await client.Serving.WaitAsync(WaitLimit);

        Assert.IsFalse(client.Connection.IsAborted);
        Assert.ContainsSingle(IsMissedDeadlineNote, harness.Log.Notes);
    }
}
