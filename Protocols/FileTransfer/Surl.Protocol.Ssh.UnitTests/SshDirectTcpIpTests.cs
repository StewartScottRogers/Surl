using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>direct-tcpip</c> channels (RFC 4254, section 7.2; ADR-0051 Amendment 3): the open, its
/// refusals with the reason codes of section 5.1, the relay both ways within the windows of section
/// 5.2, <c>EOF</c> and <c>CLOSE</c> (section 5.3), the faults and the events. Every message is built
/// here by hand from the RFC; the destination is an in-memory origin the test plays.
/// </summary>
[TestClass]
public sealed class SshDirectTcpIpTests
{
    private const uint ClientChannel = 7;
    private const string Target = "127.0.0.1:8080";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Open_WithNoForwarding_IsAdministrativelyProhibited()
    {
        var run = await LogInWithoutForwardingAsync();

        run.Client.Send(OpenDirect());

        CollectionAssert.AreEqual(OpenFailure(1, "Administratively prohibited"), await run.Client.ReceiveAsync());
        Assert.IsEmpty(run.Events.Events.OfType<SshForwardedChannelEvent>());
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_AllowedDestination_IsConfirmedAndRelaysBytesBothWays()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));

        run.Client.Send(OpenDirect());
        CollectionAssert.AreEqual(Concat([91], UInt32(ClientChannel), UInt32(0), UInt32(2097152), UInt32(32768)), await run.Client.ReceiveAsync());
        run.Client.Send(Data(Ascii("GET / HTTP/1.0\r\n\r\n")));
        CollectionAssert.AreEqual(Ascii("GET / HTTP/1.0\r\n\r\n"), await origin.ReadServerBytesAsync(18, TestContext.CancellationToken));
        origin.Send(Ascii("HTTP/1.0 200 OK\r\n\r\n"));

        CollectionAssert.AreEqual(ServerData(Ascii("HTTP/1.0 200 OK\r\n\r\n")), await run.Client.ReceiveAsync());
        Assert.AreEqual(SshForwardedChannelPhase.Opened, run.Forwarded.Single().Phase);
        Assert.AreEqual(new OriginConnectionRequest("127.0.0.1", 8080, TimeSpan.FromSeconds(10)), run.Connector.Requests.Single());
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_AllowedDestination_PublishesTheEventsWithSchemeCommandTargetAndBytes()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();
        run.Client.Send(Data(Ascii("abc")));
        await origin.ReadServerBytesAsync(3, TestContext.CancellationToken);
        origin.Send(Ascii("hello"));
        await run.Client.ReceiveAsync();

        run.Client.Send(Concat([97], UInt32(0)));
        await run.Client.ReceiveAsync();
        var closed = await WaitForClosedAsync(run);

        var opened = run.Forwarded[0];
        Assert.AreEqual("ssh", opened.Scheme);
        Assert.AreEqual("direct-tcpip", opened.Command);
        Assert.AreEqual(Target, opened.Target);
        Assert.AreEqual(1, opened.ExchangeId);
        Assert.AreEqual("192.0.2.9:5555", opened.Originator);
        Assert.AreEqual(SshForwardedChannelPhase.Opened, opened.Phase);
        Assert.AreEqual(SshForwardedChannelPhase.Closed, closed.Phase);
        Assert.AreEqual(3, closed.BytesToOrigin);
        Assert.AreEqual(5, closed.BytesFromOrigin);
        Assert.AreEqual(SshForwardedChannelEnd.Client, closed.ClosedBy);
        Assert.AreEqual(run.Forwarded[0].Account, closed.Account);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_DestinationNotAllowed_IsAdministrativelyProhibitedWithoutAConnect()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(OpenDirect("10.9.9.9", 80));

        CollectionAssert.AreEqual(OpenFailure(1, "Administratively prohibited"), await run.Client.ReceiveAsync());
        Assert.IsEmpty(run.Connector.Requests);
        var refused = run.Forwarded.Single();
        Assert.AreEqual(SshForwardedChannelPhase.Refused, refused.Phase);
        Assert.AreEqual(1u, refused.ReasonCode);
        Assert.AreEqual("10.9.9.9:80", refused.Target);
        CollectionAssert.Contains(
            run.Client.Log.Notes.ToArray(), "SSH direct-tcpip to 10.9.9.9:80 refused: the host and port are neither loopback nor listed");
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_HostWithControlCharacters_IsRenderedInTheRefusalLogLine()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(OpenDirect("a\r\nb", 80));

        await run.Client.ReceiveAsync();
        CollectionAssert.Contains(
            run.Client.Log.Notes.ToArray(), @"SSH direct-tcpip to a\r\nb:80 refused: the host and port are neither loopback nor listed");
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_PortOutsideTheRange_IsAdministrativelyProhibited()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(OpenDirect("127.0.0.1", 65536));

        CollectionAssert.AreEqual(OpenFailure(1, "Administratively prohibited"), await run.Client.ReceiveAsync());
        Assert.IsEmpty(run.Connector.Requests);
        await CloseAsync(run);
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.Refused)]
    [DataRow(OriginConnectionFailure.HostNotFound)]
    [DataRow(OriginConnectionFailure.Unreachable)]
    [DataRow(OriginConnectionFailure.TimedOut)]
    public async Task Open_OriginConnectFails_IsConnectFailedWithNoExceptionText(OriginConnectionFailure failure)
    {
        var run = await LogInAsync(connector => connector.ScriptFailure("127.0.0.1", 8080, failure));

        run.Client.Send(OpenDirect());

        CollectionAssert.AreEqual(OpenFailure(2, "Connect failed"), await run.Client.ReceiveAsync());
        var refused = run.Forwarded.Single();
        Assert.AreEqual(2u, refused.ReasonCode);
        CollectionAssert.Contains(run.Client.Log.Notes.ToArray(), $"SSH direct-tcpip to {Target} failed: {failure}");
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_NoAddressOfTheHostAllowed_IsConnectFailedAndTheLogNamesTheAddressCheck()
    {
        var run = await LogInAsync(connector => connector.ScriptFailure("localhost", 8080, OriginConnectionFailure.NotAllowed));

        run.Client.Send(OpenDirect("localhost"));

        CollectionAssert.AreEqual(OpenFailure(2, "Connect failed"), await run.Client.ReceiveAsync());
        Assert.AreEqual(2u, run.Forwarded.Single().ReasonCode);
        CollectionAssert.Contains(
            run.Client.Log.Notes.ToArray(),
            "SSH direct-tcpip to localhost:8080 refused: the host and port pass, but none of the addresses the host resolves to is loopback or listed");
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_TenChannelsOpen_TheNextIsResourceShortageWithoutAConnect()
    {
        var run = await LogInAsync(connector =>
        {
            for (var channel = 0; channel < SshConnectionProtocol.MaxOpenChannels; channel++)
            {
                connector.ScriptConnection("127.0.0.1", 8080, new SshTestPipeConnection());
            }
        });
        for (uint channel = 0; channel < SshConnectionProtocol.MaxOpenChannels; channel++)
        {
            run.Client.Send(OpenDirect(clientChannel: 100 + channel));
            Assert.AreEqual(91, (await run.Client.ReceiveAsync())[0]);
        }

        run.Client.Send(OpenDirect(clientChannel: 200));

        CollectionAssert.AreEqual(Concat([92], UInt32(200), UInt32(4), String("Too many channels"), String(string.Empty)), await run.Client.ReceiveAsync());
        Assert.HasCount(SshConnectionProtocol.MaxOpenChannels, run.Connector.Requests);
        Assert.AreEqual(4u, run.Forwarded.Last().ReasonCode);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Open_FieldsCutShort_IsDisconnectProtocolError()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(Concat([90], String("direct-tcpip"), UInt32(ClientChannel), UInt32(2097152), UInt32(32768), String("127.0.0.1"), UInt32(8080), String("192.0.2.9")));

        await AssertDisconnectAsync(run);
    }

    [TestMethod]
    public async Task Open_FieldsRunOn_IsDisconnectProtocolError()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(Concat(OpenDirect(), [0]));

        await AssertDisconnectAsync(run);
    }

    [TestMethod]
    public async Task Open_OriginatorPortPastTheRange_IsDisconnectProtocolError()
    {
        var run = await LogInAsync(_ => { });

        run.Client.Send(OpenDirect(originatorPort: 65536));

        await AssertDisconnectAsync(run);
    }

    [TestMethod]
    public async Task Origin_Closing_SendsEofAndCloseAndTheClientsCloseIsTheLastWord()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();
        run.Client.Send(Data(Ascii("ping")));
        await origin.ReadServerBytesAsync(4, TestContext.CancellationToken);
        origin.Send(Ascii("pong"));
        origin.CloseClientWrites();

        CollectionAssert.AreEqual(ServerData(Ascii("pong")), await run.Client.ReceiveAsync());
        CollectionAssert.AreEqual(Concat([96], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        CollectionAssert.AreEqual(Concat([97], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        run.Client.Send(Concat([97], UInt32(0)));
        await AssertNextIsRequestFailureAsync(run.Client);
        var closed = await WaitForClosedAsync(run);

        Assert.AreEqual(SshForwardedChannelEnd.Origin, closed.ClosedBy);
        Assert.AreEqual(4, closed.BytesToOrigin);
        Assert.AreEqual(4, closed.BytesFromOrigin);
        Assert.IsTrue(origin.Aborted);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Client_Close_ClosesTheOriginAndIsAnsweredWithClose()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();

        run.Client.Send(Concat([97], UInt32(0)));

        CollectionAssert.AreEqual(Concat([97], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        var closed = await WaitForClosedAsync(run);
        Assert.AreEqual(SshForwardedChannelEnd.Client, closed.ClosedBy);
        Assert.IsTrue(origin.Aborted);
        await AssertNextIsRequestFailureAsync(run.Client);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Client_Eof_ShutsTheOriginsWriteSideAndTheOriginMayStillAnswer()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();

        run.Client.Send(Data(Ascii("last")));
        run.Client.Send(Concat([96], UInt32(0)));

        CollectionAssert.AreEqual(Ascii("last"), await origin.ReadServerBytesAsync(4, TestContext.CancellationToken));
        Assert.IsNull(await origin.ReadServerBytesAsync(1, TestContext.CancellationToken));
        Assert.IsTrue(origin.WritesCompleted);
        origin.Send(Ascii("late"));
        CollectionAssert.AreEqual(ServerData(Ascii("late")), await run.Client.ReceiveAsync());
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Origin_DataBeyondTheClientsWindowAndPacketSize_WaitsForWindowAdjust()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect(window: 6, maxPacket: 4));
        await run.Client.ReceiveAsync();

        origin.Send(Ascii("abcdefghij"));

        CollectionAssert.AreEqual(ServerData(Ascii("abcd")), await run.Client.ReceiveAsync());
        CollectionAssert.AreEqual(ServerData(Ascii("ef")), await run.Client.ReceiveAsync());
        run.Client.Send(Concat([93], UInt32(0), UInt32(4)));
        CollectionAssert.AreEqual(ServerData(Ascii("ghij")), await run.Client.ReceiveAsync());
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Client_Close_WhileTheOriginWaitsForWindow_EndsTheRelayAsTheClients()
    {
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin));
        run.Client.Send(OpenDirect(window: 0));
        await run.Client.ReceiveAsync();
        origin.Send(Ascii("stuck"));

        run.Client.Send(Concat([97], UInt32(0)));

        CollectionAssert.AreEqual(Concat([97], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        var closed = await WaitForClosedAsync(run);
        Assert.AreEqual(SshForwardedChannelEnd.Client, closed.ClosedBy);
        Assert.AreEqual(0, closed.BytesFromOrigin);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Origin_ReadFails_EndsTheChannelAsTheOrigins()
    {
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, new FailingOriginConnection(failReads: true, failWrites: false)));

        run.Client.Send(OpenDirect());

        await run.Client.ReceiveAsync();
        CollectionAssert.AreEqual(Concat([96], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        CollectionAssert.AreEqual(Concat([97], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        Assert.AreEqual(SshForwardedChannelEnd.Origin, (await WaitForClosedAsync(run)).ClosedBy);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Origin_WriteFails_EndsTheChannelAsTheOrigins()
    {
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, new FailingOriginConnection(failReads: false, failWrites: true)));
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();

        run.Client.Send(Data(Ascii("x")));

        CollectionAssert.AreEqual(Concat([96], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        CollectionAssert.AreEqual(Concat([97], UInt32(ClientChannel)), await run.Client.ReceiveAsync());
        Assert.AreEqual(SshForwardedChannelEnd.Origin, (await WaitForClosedAsync(run)).ClosedBy);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task ConnectionCutOff_WhileRelaying_EndsTheRelayAndStillPublishesTheClose()
    {
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var origin = new SshTestPipeConnection();
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin), cancellationToken: cutOff.Token);
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();

        await cutOff.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => run.Serving);
        Assert.AreEqual(SshForwardedChannelPhase.Closed, (await WaitForClosedAsync(run)).Phase);
        Assert.IsTrue(origin.Aborted);
    }

    [TestMethod]
    public async Task ConnectionCutOff_WhileRelayingToAnOriginThatClosesSlowly_ClosesTheOriginAllTheSame()
    {
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var origin = new FailingOriginConnection(failReads: false, failWrites: false);
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, origin), cancellationToken: cutOff.Token);
        run.Client.Send(OpenDirect());
        await run.Client.ReceiveAsync();

        await cutOff.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => run.Serving);
        Assert.AreEqual(SshForwardedChannelPhase.Closed, (await WaitForClosedAsync(run)).Phase);
        Assert.IsTrue(origin.Aborted);
    }

    [TestMethod]
    public async Task Fault_DropAtTheCommandStage_CutsTheSessionAfterTheAllowCheckAndBeforeTheConnect()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Command = "direct-tcpip" });
        var run = await LogInAsync(_ => { }, faults: plan);

        run.Client.Send(OpenDirect());

        await run.Serving.WaitAsync(TestContext.CancellationToken);
        Assert.IsTrue(run.Client.Connection.Aborted);
        Assert.IsEmpty(run.Connector.Requests);
        var point = plan.Points.Single();
        Assert.AreEqual(FaultStage.Command, point.Stage);
        Assert.AreEqual("ssh", point.Scheme);
        Assert.AreEqual("direct-tcpip", point.Command);
        Assert.AreEqual(Target, point.Path);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Drop, FaultStage.Command, 1, Target), run.Events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    public async Task Fault_ForADestinationNotAllowed_IsNeverAsked()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Command = "direct-tcpip" });
        var run = await LogInAsync(_ => { }, faults: plan);

        run.Client.Send(OpenDirect("10.9.9.9", 80));

        CollectionAssert.AreEqual(OpenFailure(1, "Administratively prohibited"), await run.Client.ReceiveAsync());
        Assert.IsEmpty(plan.Points);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Fault_ForAnotherCommand_DoesNotTouchTheOpen()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Command = "scp" });
        var run = await LogInAsync(connector => connector.ScriptConnection("127.0.0.1", 8080, new SshTestPipeConnection()), faults: plan);

        run.Client.Send(OpenDirect());

        Assert.AreEqual(91, (await run.Client.ReceiveAsync())[0]);
        await CloseAsync(run);
    }

    [TestMethod]
    public async Task Fault_Delay_HoldsTheOpenUntilItsTimeThenConnects()
    {
        var clock = new ManualTimeProvider();
        var idleClock = new RecordingIdleClock();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Command = "direct-tcpip", DelayMilliseconds = 500 });
        var run = await LogInAsync(
            connector => connector.ScriptConnection("127.0.0.1", 8080, new SshTestPipeConnection()),
            faults: plan,
            timeProvider: clock,
            idleClock: idleClock);

        run.Client.Send(OpenDirect());
        await idleClock.FirstPause.WaitAsync(TestContext.CancellationToken);

        Assert.IsEmpty(run.Connector.Requests);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(91, (await run.Client.ReceiveAsync())[0]);
        Assert.HasCount(1, run.Connector.Requests);
        Assert.AreEqual(FaultKind.Delay, run.Events.Events.OfType<FaultAppliedEvent>().Single().Kind);
        await CloseAsync(run);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Open_WhileAnotherChannelIsStillConnecting_DoesNotStallTheOtherChannel()
    {
        var gated = new GatedOriginConnector(8080);
        var other = new SshTestPipeConnection();
        gated.Inner.ScriptConnection("127.0.0.1", 8081, other);
        var run = await StartAsync(new SshTcpForwarding(SshForwardingRule.LoopbackOnly, gated), new InMemoryOriginConnector(), null, null, null, null);
        run.Client.Send(OpenDirect(clientChannel: 11));
        await gated.ConnectStarted.WaitAsync(TestContext.CancellationToken);

        run.Client.Send(OpenDirect(port: 8081, clientChannel: 12));
        CollectionAssert.AreEqual(Concat([91], UInt32(12), UInt32(0), UInt32(2097152), UInt32(32768)), await run.Client.ReceiveAsync());
        run.Client.Send(Data(Ascii("ping")));
        CollectionAssert.AreEqual(Ascii("ping"), await other.ReadServerBytesAsync(4, TestContext.CancellationToken));
        other.Send(Ascii("pong"));
        CollectionAssert.AreEqual(Concat([94], UInt32(12), UInt32(4), Ascii("pong")), await run.Client.ReceiveAsync());
        Assert.HasCount(1, run.Forwarded.Where(forwarded => forwarded.Phase == SshForwardedChannelPhase.Opened));

        gated.Release(new SshTestPipeConnection());
        CollectionAssert.AreEqual(Concat([91], UInt32(11), UInt32(1), UInt32(2097152), UInt32(32768)), await run.Client.ReceiveAsync());
        await CloseAsync(run);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Open_ConnectFailsAfterAnotherChannelOpened_IsConnectFailedAndFreesItsPlace()
    {
        var gated = new GatedOriginConnector(8080);
        var run = await StartAsync(new SshTcpForwarding(SshForwardingRule.LoopbackOnly, gated), new InMemoryOriginConnector(), null, null, null, null);
        run.Client.Send(OpenDirect());
        await gated.ConnectStarted.WaitAsync(TestContext.CancellationToken);

        gated.Fail(new OriginConnectionException(OriginConnectionFailure.Refused, "refused"));

        CollectionAssert.AreEqual(OpenFailure(2, "Connect failed"), await run.Client.ReceiveAsync());
        await CloseAsync(run);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Open_ConnectionEndsWhileTheConnectIsPending_ClosesTheOriginWithoutAChannel()
    {
        var gated = new GatedOriginConnector(8080);
        var origin = new SshTestPipeConnection();
        var settled = new SshTestPipeConnection();
        gated.Inner.ScriptConnection("127.0.0.1", 8081, settled);
        var run = await StartAsync(new SshTcpForwarding(SshForwardingRule.LoopbackOnly, gated), new InMemoryOriginConnector(), null, null, null, null);
        run.Client.Send(OpenDirect());
        await gated.ConnectStarted.WaitAsync(TestContext.CancellationToken);
        run.Client.Send(OpenDirect(port: 8081, clientChannel: 12));
        await run.Client.ReceiveAsync();

        // The server marks the connection as ending, and only then ends each open channel and closes
        // its origin: the settled channel's origin being closed is the signal the open still pending
        // meets an ending connection when it is released.
        run.Client.Connection.CloseClientWrites();
        await settled.AbortedSignal.WaitAsync(TestContext.CancellationToken);

        gated.Release(origin);

        await run.Serving.WaitAsync(TestContext.CancellationToken);
        Assert.IsTrue(origin.Aborted);
        Assert.HasCount(1, run.Forwarded.Where(forwarded => forwarded.Phase == SshForwardedChannelPhase.Opened));
        Assert.IsEmpty(run.Forwarded.Where(forwarded => forwarded.Target == "127.0.0.1:8080"));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task Open_ConnectIsCutOff_EndsTheOpenSilently()
    {
        var gated = new GatedOriginConnector(8080);
        var run = await StartAsync(new SshTcpForwarding(SshForwardingRule.LoopbackOnly, gated), new InMemoryOriginConnector(), null, null, null, null);
        run.Client.Send(OpenDirect());
        await gated.ConnectStarted.WaitAsync(TestContext.CancellationToken);

        gated.Fail(new IOException("cut off"));

        run.Client.Connection.CloseClientWrites();
        await run.Serving.WaitAsync(TestContext.CancellationToken);
        Assert.IsEmpty(run.Forwarded);
    }

    [TestMethod]
    public async Task Fault_Error_AnswersConnectFailedWithoutAConnect()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Command = "direct-tcpip", Reply = "anything" });
        var run = await LogInAsync(_ => { }, faults: plan);

        run.Client.Send(OpenDirect());

        CollectionAssert.AreEqual(OpenFailure(2, "Connect failed"), await run.Client.ReceiveAsync());
        Assert.IsEmpty(run.Connector.Requests);
        Assert.AreEqual(FaultKind.Error, run.Events.Events.OfType<FaultAppliedEvent>().Single().Kind);
        Assert.AreEqual(2u, run.Forwarded.Single().ReasonCode);
        await CloseAsync(run);
    }

    [TestMethod]
    public void Server_WithAContentStoreAndNoForwarding_Throws()
    {
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(new ManualTimeProvider()), new());

        Assert.ThrowsExactly<ArgumentNullException>(() =>
            new SshProtocolServer(RsaHostKeys, RsaOffer, new AnonymousAuthenticationPolicy(), new FixedRandomSource(), store, null!));
    }

    [TestMethod]
    public void Server_WithAContentStoreAndForwarding_IsCreated()
    {
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(new ManualTimeProvider()), new());
        var forwarding = new SshTcpForwarding(SshForwardingRule.LoopbackOnly, new InMemoryOriginConnector());

        var server = new SshProtocolServer(RsaHostKeys, RsaOffer, new AnonymousAuthenticationPolicy(), new FixedRandomSource(), store, forwarding);

        CollectionAssert.AreEqual(new[] { "scp", "sftp" }, server.Schemes.ToArray());
    }

    private static byte[] OpenDirect(
        string host = "127.0.0.1",
        uint port = 8080,
        uint clientChannel = ClientChannel,
        uint window = 2097152,
        uint maxPacket = 32768,
        uint originatorPort = 5555) =>
        Concat([90], String("direct-tcpip"), UInt32(clientChannel), UInt32(window), UInt32(maxPacket), String(host), UInt32(port), String("192.0.2.9"), UInt32(originatorPort));

    private static byte[] OpenFailure(uint reason, string description) =>
        Concat([92], UInt32(ClientChannel), UInt32(reason), String(description), String(string.Empty));

    private static byte[] Data(byte[] data) => Concat([94], UInt32(0), UInt32((uint)data.Length), data);

    private static byte[] ServerData(byte[] data) => Concat([94], UInt32(ClientChannel), UInt32((uint)data.Length), data);

    private static async Task AssertNextIsRequestFailureAsync(SshTestTransportClient client)
    {
        client.Send(Concat([80], String("probe"), [1]));
        CollectionAssert.AreEqual(new byte[] { 82 }, await client.ReceiveAsync());
    }

    private static async Task AssertDisconnectAsync(ForwardingRun run)
    {
        CollectionAssert.AreEqual(Concat([1], UInt32(2), String("Protocol error"), String(string.Empty)), await run.Client.ReceiveAsync());
        await run.Serving;
    }

    private static async Task CloseAsync(ForwardingRun run)
    {
        run.Client.Connection.CloseClientWrites();
        await run.Serving;
    }

    private async Task<SshForwardedChannelEvent> WaitForClosedAsync(ForwardingRun run)
    {
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        giveUp.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            var closed = run.Forwarded.FirstOrDefault(forwarded => forwarded.Phase == SshForwardedChannelPhase.Closed);
            if (closed is not null)
            {
                return closed;
            }

            Assert.IsFalse(giveUp.IsCancellationRequested, "The channel was never reported closed.");
            await Task.Yield();
        }
    }

    private Task<ForwardingRun> LogInWithoutForwardingAsync() =>
        StartAsync(null, new InMemoryOriginConnector(), null, null, null, null);

    private Task<ForwardingRun> LogInAsync(
        Action<InMemoryOriginConnector> script,
        IFaultPlan? faults = null,
        TimeProvider? timeProvider = null,
        IIdleClock? idleClock = null,
        CancellationToken? cancellationToken = null)
    {
        var connector = new InMemoryOriginConnector();
        script(connector);

        return StartAsync(new SshTcpForwarding(SshForwardingRule.LoopbackOnly, connector), connector, faults, timeProvider, idleClock, cancellationToken);
    }

    private async Task<ForwardingRun> StartAsync(
        SshTcpForwarding? forwarding,
        InMemoryOriginConnector connector,
        IFaultPlan? faults,
        TimeProvider? timeProvider,
        IIdleClock? idleClock,
        CancellationToken? cancellationToken)
    {
        var events = new RecordingSurlEventPublisher();
        var client = new SshTestTransportClient("aes128-ctr", "hmac-sha2-256", cancellationToken ?? TestContext.CancellationToken);
        var server = new SshProtocolServer(
            RsaHostKeys,
            RsaOffer,
            new AnonymousAuthenticationPolicy(),
            new FixedRandomSource(),
            SshReExchangeLimits.Default,
            new SshTestChannelHandlers(),
            forwarding);
        var serving = await client.OpenAsync(
            server,
            timeProvider ?? TimeProvider.System,
            configureContext: context => context with
            {
                Events = events,
                Faults = faults ?? EmptyFaultPlan.Instance,
                IdleClock = idleClock ?? NoIdleClock.Instance,
            });
        client.Send(Concat([5], String("ssh-userauth")));
        CollectionAssert.AreEqual(Concat([6], String("ssh-userauth")), await client.ReceiveAsync());
        client.Send(Concat([50], String("alice"), String("ssh-connection"), String("none")));
        CollectionAssert.AreEqual(new byte[] { 52 }, await client.ReceiveAsync());

        return new ForwardingRun(client, serving, events, connector);
    }

    private sealed record ForwardingRun(SshTestTransportClient Client, Task Serving, RecordingSurlEventPublisher Events, InMemoryOriginConnector Connector)
    {
        public IReadOnlyList<SshForwardedChannelEvent> Forwarded => [.. Events.Events.OfType<SshForwardedChannelEvent>()];
    }

    // Holds the connect to one port until the test answers it; every other port is the inner connector's.
    private sealed class GatedOriginConnector(int gatedPort) : IOriginConnector
    {
        private readonly TaskCompletionSource<IConnection> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public InMemoryOriginConnector Inner { get; } = new();

        public Task ConnectStarted => started.Task;

        public void Release(IConnection origin) => answer.SetResult(origin);

        public void Fail(Exception failure) => answer.SetException(failure);

        public async ValueTask<IConnection> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (port != gatedPort)
            {
                return await Inner.ConnectAsync(host, port, timeout, cancellationToken);
            }

            started.SetResult();

            return await answer.Task.WaitAsync(cancellationToken);
        }
    }

    // A destination whose reads or writes fail, as a reset connection does; otherwise it waits for the relay to cut it.
    private sealed class FailingOriginConnection(bool failReads, bool failWrites) : IConnection
    {
        public System.Net.EndPoint LocalEndPoint { get; } = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 1);

        public System.Net.EndPoint RemoteEndPoint { get; } = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 2);

        public TlsSession? TlsSession => null;

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            if (failReads)
            {
                throw new IOException("reset");
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);

            return 0;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            failWrites ? throw new IOException("reset") : ValueTask.CompletedTask;

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public bool Aborted { get; private set; }

        public void Abort() => Aborted = true;

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public async ValueTask DisposeAsync() => await Task.Yield();
    }
}
