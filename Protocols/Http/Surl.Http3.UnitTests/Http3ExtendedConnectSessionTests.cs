using System.Text;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// An <see cref="Http3ExtendedConnectSession"/> as its handler uses it (BL-411, ADR-0086 decision 3):
/// HTTP datagrams (RFC 9297 section 2.1), capsules in the request stream's <c>DATA</c> frames
/// (section 3.2) and the streams whose header names the session (draft-ietf-webtrans-http3-16
/// section 4.3: signal 0x41 or type 0x54, then the session ID). Every byte is written from those
/// sections.
/// </summary>
[TestClass]
public sealed class Http3ExtendedConnectSessionTests
{
    private const ulong H3ExcessiveLoad = 0x107;
    private const ulong H3MessageError = 0x10e;

    // WT_REQUIREMENTS_NOT_MET (draft-ietf-webtrans-http3-16 section 9.5).
    private const ulong WtRequirementsNotMet = 0x212c0d48;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ReceiveDatagramAsync_DatagramWhoseQuarterStreamIdNamesTheSession_ReturnsItsPayload()
    {
        using var client = new Http3TestQuicClient();
        var received = await OpenSessionAsync(client, async (session, token) => await session.ReceiveDatagramAsync(token), () =>
            client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicDatagramFrame(Convert.FromHexString("00" + "6869")))));

        Assert.AreEqual("hi", Encoding.ASCII.GetString(received!));
    }

    [TestMethod]
    public async Task SendDatagramAsync_ClientOffersDatagramFrames_SendsTheQuarterStreamIdThenThePayload()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        await OpenSessionAsync(client, async (session, token) =>
        {
            await session.SendDatagramAsync("hello"u8.ToArray(), token);
            return 0;
        });
        await client.UntilAsync(() => client.OneRttFrames<QuicDatagramFrame>().Any(), Token);

        Assert.AreEqual("0068656C6C6F", Convert.ToHexString(client.OneRttFrames<QuicDatagramFrame>().Single().Data.Span), "Quarter stream ID 0, then \"hello\".");
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_CapsuleSplitAcrossDataFrames_ReturnsItsTypeAndValueThenNullAtTheFin()
    {
        using var client = new Http3TestQuicClient();
        var (capsule, end) = await OpenSessionAsync(
            client,
            async (session, token) => (await session.ReadCapsuleAsync(token), await session.ReadCapsuleAsync(token)),
            () => client.Send(0, [.. Data("00"), .. Data("0361"), .. Data("6263")], fin: true));

        Assert.AreEqual(Http3Capsule.DatagramType, capsule!.Type);
        Assert.AreEqual("abc", Encoding.ASCII.GetString(capsule.Value));
        Assert.IsNull(end);
        Assert.IsNull(client.ResetCode(0));
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_TwoCapsulesInOneDataFrame_ReturnsEachInOrder()
    {
        using var client = new Http3TestQuicClient();
        var (first, second) = await OpenSessionAsync(
            client,
            async (session, token) => (await session.ReadCapsuleAsync(token), await session.ReadCapsuleAsync(token)),
            () => client.Send(0, Data("2B0101" + "0000")));

        Assert.AreEqual(0x2BUL, first!.Type);
        Assert.AreEqual("01", Convert.ToHexString(first.Value));
        Assert.AreEqual(Http3Capsule.DatagramType, second!.Type);
        Assert.IsEmpty(second.Value);
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_CapsuleLongerThanMaxMessage_ResetsTheStreamWithExcessiveLoad()
    {
        using var client = new Http3TestQuicClient();
        var capsule = await OpenSessionAsync(
            client,
            async (session, token) => await session.ReadCapsuleAsync(token),
            () => client.Send(0, Data("00" + "412C")),
            ExchangeLimits.Default with { MaxMessageBytes = 256 });
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.IsNull(capsule);
        Assert.AreEqual(H3ExcessiveLoad, client.ResetCode(0), "A 300-byte capsule is past the 256-byte message limit, which the CONNECT's 245-byte field section is within.");
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_StreamEndsInsideACapsule_ResetsTheStreamWithMessageError()
    {
        using var client = new Http3TestQuicClient();
        var capsule = await OpenSessionAsync(
            client,
            async (session, token) => await session.ReadCapsuleAsync(token),
            () => client.Send(0, Data("00" + "05" + "61"), fin: true));
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.IsNull(capsule);
        Assert.AreEqual(H3MessageError, client.ResetCode(0), "RFC 9297 section 3.3: a stream that ends inside a capsule is malformed.");
    }

    [TestMethod]
    public async Task ReadCapsuleAsync_ClientResetsInsideACapsule_ReturnsNullWithoutAResetOfItsOwn()
    {
        using var client = new Http3TestQuicClient();
        var capsule = await OpenSessionAsync(
            client,
            async (session, token) => await session.ReadCapsuleAsync(token),
            () =>
            {
                client.Send(0, Data("00" + "05" + "61"));
                client.Reset(0);
            });

        Assert.IsNull(capsule);
        Assert.IsNull(client.ResetCode(0));
    }

    [TestMethod]
    public async Task WriteCapsuleAsync_Capsule_GoesOutInOneDataFrameAfterTheAnswer()
    {
        using var client = new Http3TestQuicClient();
        await OpenSessionAsync(client, async (session, token) =>
        {
            await session.WriteCapsuleAsync(new Http3Capsule(Http3Capsule.DatagramType, "hi"u8.ToArray()), token);
            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => session.WriteCapsuleAsync(null!, token));
            return 0;
        });
        await client.UntilAsync(() => client.Response(0).Body.Count == 4, Token);

        var frames = Http3TestQuicClient.ReadFrames(client.StreamSent(0).Data);
        Assert.AreEqual(Http3FrameType.Data, frames[^1].Type);
        Assert.AreEqual("00026869", Convert.ToHexString(frames[^1].Payload), "Type 0x00, length 2, \"hi\".");
    }

    [TestMethod]
    public async Task AcceptStreamAsync_BidirectionalStreamWithTheSignal_IsHandedToTheSessionItNames()
    {
        using var client = new Http3TestQuicClient();
        var (id, sessionId, read, afterFin) = await OpenSessionAsync(
            client,
            async (session, token) =>
            {
                var stream = (await session.AcceptStreamAsync(token))!;
                var buffer = new byte[16];
                var count = await stream.ReadAsync(buffer, token);
                await stream.WriteAsync(buffer.AsMemory(0, count), fin: true, token);
                var after = await stream.ReadAsync(buffer, token);
                await stream.StopSendingAsync(0x10c, token);
                return (stream.Id, stream.SessionId, Encoding.ASCII.GetString(buffer, 0, count), after);
            },
            () => client.Send(4, Convert.FromHexString("4041" + "00" + "70696E67"), fin: true));
        await client.UntilAsync(() => client.StreamSent(4).Fin && client.StopSendingCode(4) is not null, Token);

        Assert.AreEqual(4UL, id);
        Assert.AreEqual(0UL, sessionId);
        Assert.AreEqual("ping", read);
        Assert.AreEqual(0, afterFin);
        Assert.AreEqual("70696E67", Convert.ToHexString(client.StreamSent(4).Data));
        Assert.AreEqual(0x10cUL, client.StopSendingCode(4));
    }

    [TestMethod]
    public async Task AcceptStreamAsync_UnidirectionalStreamOfTheType_IsHandedToTheSessionItNames()
    {
        using var client = new Http3TestQuicClient();
        var (id, sessionId, read) = await OpenSessionAsync(
            client,
            async (session, token) =>
            {
                var stream = (await session.AcceptStreamAsync(token))!;
                var buffer = new byte[16];
                var count = await stream.ReadAsync(buffer, token);
                return (stream.Id, stream.SessionId, Encoding.ASCII.GetString(buffer, 0, count));
            },
            () => client.Send(Http3TestQuicClient.EncoderStreamId, Convert.FromHexString("4054" + "00" + "64617461")),
            openQpackStreams: false);

        Assert.AreEqual(Http3TestQuicClient.EncoderStreamId, id);
        Assert.AreEqual(0UL, sessionId);
        Assert.AreEqual("data", read);
    }

    // BL-2861. The handler accepts the client's stream, then queues it on its own session again as its last act:
    // the stream reaches the queue after the handler's work and before the session is removed, which is the window.
    [TestMethod]
    public async Task ServeAsync_StreamQueuedWhenTheHandlerReturns_IsRefusedAsOneNamingNoSession()
    {
        using var client = new Http3TestQuicClient();
        UnitTestExtendedConnectHandler? handler = null;
        var accepted = await OpenSessionAsync(
            client,
            async (session, token) =>
            {
                var stream = (await session.AcceptStreamAsync(token))!;
                session.Deliver(stream);
                return stream;
            },
            () => client.Send(4, Convert.FromHexString("4041" + "00" + "70696E67"), fin: true),
            onHandler: created => handler = created);
        var refused = await handler!.StreamWithoutSession.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.AreSame(accepted, refused);
        Assert.AreEqual(0UL, refused.SessionId);
    }

    [TestMethod]
    public async Task ServeAsync_RefusingAQueuedStreamThrows_LogsItAndEndsTheSessionNormally()
    {
        using var client = new Http3TestQuicClient();
        UnitTestExtendedConnectHandler? handler = null;
        var session = await OpenSessionAsync(
            client,
            async (session, token) =>
            {
                session.Deliver((await session.AcceptStreamAsync(token))!);
                return session;
            },
            () => client.Send(4, Convert.FromHexString("4041" + "00" + "70696E67"), fin: true),
            throwsOnStreamWithoutSession: true,
            onHandler: created => handler = created);
        await handler!.StreamWithoutSession.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsNull(await session.AcceptStreamAsync(Token), "The session has ended.");
    }

    [TestMethod]
    public async Task ServeAsync_SessionHandlerThrows_EndsTheSessionAndResetsItsStreamWithInternalError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestExtendedConnectHandler("webtransport-h3", async (session, token) =>
        {
            await session.RequestStream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            session.Deliver((await session.AcceptStreamAsync(token))!);
            throw new InvalidOperationException("the handler failed");
        });
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token);

        client.Send(0, UnitTestExtendedConnect.Connect(client));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);
        client.Send(4, Convert.FromHexString("4041" + "00" + "70696E67"), fin: true);
        await handler.StreamWithoutSession.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(0x102UL, client.ResetCode(0), "H3_INTERNAL_ERROR (RFC 9114 section 8.1).");
    }

    [TestMethod]
    public async Task ServeAsync_SessionHandlerThrowsWithNoStreamQueued_ResetsItsStreamWithInternalError()
    {
        using var client = new Http3TestQuicClient();
        var handler = new UnitTestExtendedConnectHandler("webtransport-h3", (_, _) => Task.FromException(new InvalidOperationException("the handler failed")));
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token);

        client.Send(0, UnitTestExtendedConnect.Connect(client));
        await client.UntilAsync(() => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(0x102UL, client.ResetCode(0), "H3_INTERNAL_ERROR (RFC 9114 section 8.1).");
    }

    [TestMethod]
    public async Task OpenUnidirectionalStreamAsync_HandlerWithAStreamType_WritesTheTypeAndSessionIdFirst()
    {
        using var client = new Http3TestQuicClient();
        var id = await OpenSessionAsync(client, async (session, token) =>
        {
            var stream = (await session.OpenUnidirectionalStreamAsync(token))!;
            await stream.WriteAsync("x"u8.ToArray(), fin: false, token);
            await stream.ResetAtAsync(0x10c, 4, token);
            return stream.Id;
        });
        await client.UntilAsync(() => client.ResetCode(id) is not null, Token);

        Assert.AreEqual(15UL, id, "The server's fourth unidirectional stream, after its control and QPACK streams.");
        Assert.StartsWith("405400", Convert.ToHexString(client.StreamSent(id).Data), "Type 0x54, then session ID 0.");
        Assert.AreEqual(0x10cUL, client.ResetCode(id));
    }

    [TestMethod]
    public async Task OpenUnidirectionalStreamAsync_StreamReset_SendsResetStream()
    {
        using var client = new Http3TestQuicClient();
        var id = await OpenSessionAsync(client, async (session, token) =>
        {
            var stream = (await session.OpenUnidirectionalStreamAsync(token))!;
            await stream.ResetAsync(0x10c, token);
            return stream.Id;
        });
        await client.UntilAsync(() => client.ResetCode(id) is not null, Token);

        Assert.AreEqual(0x10cUL, client.ResetCode(id));
    }

    [TestMethod]
    public async Task OpenUnidirectionalStreamAsync_HandlerWithoutAStreamType_ThrowsInvalidOperation()
    {
        using var client = new Http3TestQuicClient();
        var thrown = await OpenSessionAsync(
            client,
            async (session, token) => await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => session.OpenUnidirectionalStreamAsync(token)),
            unidirectionalStreamType: null);

        Assert.AreEqual("The handler for webtransport-h3 registered no unidirectional stream type.", thrown.Message);
    }

    [TestMethod]
    public async Task OpenUnidirectionalStreamAsync_ClientAllowsNoMoreStreams_ReturnsNull()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientAllowingThreeUnidirectionalStreams);
        var stream = await OpenSessionAsync(client, async (session, token) => await session.OpenUnidirectionalStreamAsync(token));

        Assert.IsNull(stream);
    }

    [TestMethod]
    public async Task ReadClientSettingsAsync_ClientSentSettings_ReturnsThem()
    {
        using var client = new Http3TestQuicClient();
        var settings = await OpenSessionAsync(
            client,
            async (session, token) => await session.ReadClientSettingsAsync(token),
            clientSettings: Http3TestQuicClient.Frame(Http3FrameType.Settings, Convert.FromHexString("3301" + "0801")));

        Assert.AreEqual(1UL, settings[0x33]);
        Assert.AreEqual(1UL, settings[0x08]);
    }

    [TestMethod]
    public async Task ClientMaxDatagramFrameSize_ClientOfferedOrNot_IsItsTransportParameter()
    {
        using var offering = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        using var silent = new Http3TestQuicClient();

        Assert.AreEqual(1024UL, await OpenSessionAsync(offering, (session, _) => Task.FromResult(session.ClientMaxDatagramFrameSize)));
        Assert.IsNull(await OpenSessionAsync(silent, (session, _) => Task.FromResult(session.ClientMaxDatagramFrameSize)));
    }

    [TestMethod]
    public async Task AcceptStreamAndReceiveDatagram_AfterTheSessionEnded_ReturnNull()
    {
        using var client = new Http3TestQuicClient();
        var session = await OpenSessionAsync(client, (session, _) => Task.FromResult(session));

        Assert.IsNull(await session.AcceptStreamAsync(Token));
        Assert.IsNull(await session.ReceiveDatagramAsync(Token));
        Assert.AreSame(session.Head, session.RequestStream.Head);
    }

    [TestMethod]
    public async Task CloseConnection_ACodeOfTheSessionsProtocol_ClosesTheConnectionWithThatCode()
    {
        using var client = new Http3TestQuicClient();

        await OpenSessionAsync(client, (session, _) =>
        {
            session.CloseConnection((Http3ErrorCode)WtRequirementsNotMet, "the client's SETTINGS lack what the protocol needs");
            return Task.FromResult(true);
        });
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(WtRequirementsNotMet, client.CloseCode, "ADR-0117 decision 0: WT_REQUIREMENTS_NOT_MET closes the connection.");
    }

    [TestMethod]
    public async Task CloseConnection_NoReason_ThrowsArgumentNull()
    {
        using var client = new Http3TestQuicClient();

        var thrown = await OpenSessionAsync(client, (session, _) =>
            Task.FromResult(Assert.ThrowsExactly<ArgumentNullException>(() => session.CloseConnection(Http3ErrorCode.NoError, null!))));

        Assert.AreEqual("reason", thrown.ParamName);
    }

    [TestMethod]
    public async Task AddShutdownWrite_NoWrite_ThrowsArgumentNull()
    {
        using var client = new Http3TestQuicClient();

        var thrown = await OpenSessionAsync(client, (session, _) =>
            Task.FromResult(Assert.ThrowsExactly<ArgumentNullException>(() => session.AddShutdownWrite(null!))));

        Assert.AreEqual("write", thrown.ParamName);
    }

    [TestMethod]
    [DataRow("connect-udp")]
    [DataRow("connect-ip")]
    public async Task ServeAsync_HandlerForAMasqueProtocol_SendsEnableConnectProtocolAndH3DatagramSettings(string protocol)
    {
        using var client = new Http3TestQuicClient();
        var options = new Http3ServerOptions { ExtendedConnectHandlers = [new UnitTestExtendedConnectHandler(protocol, (_, _) => Task.CompletedTask)] };

        await UnitTestExtendedConnect.StartAsync(client, options, Token);
        await client.UntilAsync(() => client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data.Length >= 12, Token);

        // Control stream type 0x00; SETTINGS (0x04), 9 bytes: MAX_FIELD_SECTION_SIZE (0x06) 1048576,
        // ENABLE_CONNECT_PROTOCOL (0x08) 1 (RFC 9220 section 3), H3_DATAGRAM (0x33) 1 (RFC 9297 section 2.1.1).
        Assert.AreEqual("00" + "0409" + "0680100000" + "0801" + "3301", Convert.ToHexString(client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data));
    }

    [TestMethod]
    public async Task ReceiveDatagramAsync_ConnectUdpAndConnectIpSessions_EachGetsOnlyTheDatagramsOfItsOwnStream()
    {
        using var client = new Http3TestQuicClient();
        var udpReceived = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ipReceived = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var udp = new UnitTestExtendedConnectHandler("connect-udp", async (session, token) =>
        {
            await session.RequestStream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            udpReceived.SetResult(Convert.ToHexString((await session.ReceiveDatagramAsync(token))!));
        });
        var ip = new UnitTestExtendedConnectHandler("connect-ip", async (session, token) =>
        {
            await session.RequestStream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            ipReceived.SetResult(Convert.ToHexString((await session.ReceiveDatagramAsync(token))!));
        });
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [udp, ip] }, Token);
        client.Send(0, UnitTestExtendedConnect.Connect(client, "connect-udp"));
        client.Send(4, UnitTestExtendedConnect.Connect(client, "connect-ip"));

        // RFC 9297 section 2.1: quarter stream ID (stream 4 / 4 = 1), then the payload. Stream 4's datagram comes first.
        SendQuicDatagram(client, "01" + "AA"); // for stream 4, the connect-ip session
        SendQuicDatagram(client, "00" + "BB"); // for stream 0, the connect-udp session
        SendQuicDatagram(client, "02" + "CC"); // for stream 8, which has no session
        var udpPayload = await udpReceived.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var ipPayload = await ipReceived.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.AreEqual("BB", udpPayload);
        Assert.AreEqual("AA", ipPayload);
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_ClientEnabledDatagramsAndTheFrameFits_SendsOneQuicDatagram()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        var sent = await OpenSessionAsync(
            client,
            async (session, token) => await SendAfterSettingsAsync(session, Convert.FromHexString("00" + "6869"), token),
            clientSettings: ClientSettingsH3Datagram("01"),
            protocol: "connect-udp");
        await client.UntilAsync(() => client.OneRttFrames<QuicDatagramFrame>().Any(), Token);

        Assert.IsTrue(sent);
        // Quarter stream ID 0 (RFC 9297 section 2.1), context ID 0 (RFC 9298 section 5), then "hi".
        Assert.AreEqual("00" + "00" + "6869", Convert.ToHexString(client.OneRttFrames<QuicDatagramFrame>().Single().Data.Span));
        Assert.IsEmpty(client.Response(0).Body);
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_ClientSentNoH3DatagramSetting_WritesADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        var sent = await OpenSessionAsync(client, async (session, token) => await SendAfterSettingsAsync(session, Convert.FromHexString("00" + "6869"), token), protocol: "connect-udp");

        await AssertCapsuleOnlyAsync(client, sent, "00" + "03" + "00" + "6869");
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_ClientSentH3DatagramZero_WritesADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        var sent = await OpenSessionAsync(
            client,
            async (session, token) => await SendAfterSettingsAsync(session, Convert.FromHexString("00" + "6869"), token),
            clientSettings: ClientSettingsH3Datagram("00"),
            protocol: "connect-udp");

        await AssertCapsuleOnlyAsync(client, sent, "00" + "03" + "00" + "6869");
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_ClientTakesNoDatagramFrames_WritesADatagramCapsule()
    {
        using var client = new Http3TestQuicClient();
        var sent = await OpenSessionAsync(
            client,
            async (session, token) => await SendAfterSettingsAsync(session, Convert.FromHexString("00" + "6869"), token),
            clientSettings: ClientSettingsH3Datagram("01"),
            protocol: "connect-udp");

        await AssertCapsuleOnlyAsync(client, sent, "00" + "03" + "00" + "6869");
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_PayloadTooLargeForTheClientsDatagramFrames_WritesADatagramCapsule()
    {
        using var client = new Http3TestQuicClient(UnitTestExtendedConnect.ClientOfferingDatagramFrames);
        var payload = new byte[1200];
        var sent = await OpenSessionAsync(
            client,
            async (session, token) => await SendAfterSettingsAsync(session, payload, token),
            clientSettings: ClientSettingsH3Datagram("01"),
            protocol: "connect-udp");
        await client.UntilAsync(() => client.Response(0).Body.Count == 3 + 1200, Token);

        Assert.IsTrue(sent);
        Assert.IsEmpty(client.OneRttFrames<QuicDatagramFrame>());
        // Capsule type 0x00, length 1200 as the two-byte variable-length integer 0x44B0 (RFC 9000 section 16), then the payload.
        Assert.StartsWith("0044B0", Convert.ToHexString(client.Response(0).Body.ToArray()));
    }

    [TestMethod]
    public async Task SendHttpDatagramAsync_PayloadFitsNeitherADatagramNorACapsule_IsDroppedAndSendsNothing()
    {
        using var client = new Http3TestQuicClient();
        var sent = await OpenSessionAsync(
            client,
            async (session, token) => await SendAfterSettingsAsync(session, new byte[300], token),
            limits: ExchangeLimits.Default with { MaxMessageBytes = 256 },
            protocol: "connect-udp");

        Assert.IsFalse(sent, "No datagram frames from the client, and 300 bytes is past the 256-byte capsule limit.");
        Assert.IsEmpty(client.OneRttFrames<QuicDatagramFrame>());
        Assert.IsEmpty(client.Response(0).Body);
    }

    private async Task AssertCapsuleOnlyAsync(Http3TestQuicClient client, bool sent, string expectedCapsuleHex)
    {
        await client.UntilAsync(() => client.Response(0).Body.Count > 0, Token);

        Assert.IsTrue(sent);
        Assert.IsEmpty(client.OneRttFrames<QuicDatagramFrame>());
        Assert.AreEqual(expectedCapsuleHex, Convert.ToHexString(client.Response(0).Body.ToArray()), "RFC 9297 section 3.5: type 0x00, length, then the HTTP Datagram payload (context ID 0, \"hi\").");
    }

    // The client's SETTINGS frame holding H3_DATAGRAM (0x33) = the one-byte value.
    private static byte[] ClientSettingsH3Datagram(string valueHex) =>
        Http3TestQuicClient.Frame(Http3FrameType.Settings, Convert.FromHexString("33" + valueHex));

    // Waits for the client's SETTINGS (they travel on the control stream, apart from the CONNECT), then sends the HTTP datagram.
    private static async Task<bool> SendAfterSettingsAsync(Http3ExtendedConnectSession session, byte[] payload, CancellationToken token)
    {
        await session.ReadClientSettingsAsync(token);
        return await session.SendHttpDatagramAsync(payload, token);
    }

    private static void SendQuicDatagram(Http3TestQuicClient client, string hex) =>
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicDatagramFrame(Convert.FromHexString(hex))));

    private static byte[] Data(string hex) => Http3TestQuicClient.Frame(Http3FrameType.Data, Convert.FromHexString(hex));

    // Opens session 0, answered 200, runs the script, then sends what the test sends after the answer; returns the script's result.
    private async Task<T> OpenSessionAsync<T>(
        Http3TestQuicClient client,
        Func<Http3ExtendedConnectSession, CancellationToken, Task<T>> script,
        Action? afterAnswer = null,
        ExchangeLimits? limits = null,
        bool openQpackStreams = true,
        ulong? unidirectionalStreamType = UnitTestExtendedConnectHandler.WebTransportStreamType,
        byte[]? clientSettings = null,
        string protocol = "webtransport-h3",
        bool throwsOnStreamWithoutSession = false,
        Action<UnitTestExtendedConnectHandler>? onHandler = null)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new UnitTestExtendedConnectHandler(protocol, async (session, token) =>
        {
            await session.RequestStream.WriteHeadersAsync([new(":status", "200")], endStream: false, token);
            try
            {
                result.SetResult(await script(session, token));
            }
            catch (Exception exception)
            {
                result.SetException(exception);
            }
        })
        {
            UnidirectionalStreamType = unidirectionalStreamType,
            ThrowsOnStreamWithoutSession = throwsOnStreamWithoutSession,
        };
        onHandler?.Invoke(handler);
        await UnitTestExtendedConnect.StartAsync(client, new Http3ServerOptions { ExtendedConnectHandlers = [handler] }, Token, limits, openQpackStreams: openQpackStreams, clientSettings: clientSettings);

        client.Send(0, UnitTestExtendedConnect.Connect(client, protocol));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);
        afterAnswer?.Invoke();
        return await result.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }
}
