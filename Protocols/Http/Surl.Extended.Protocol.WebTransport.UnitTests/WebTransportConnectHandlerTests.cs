using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// How an extended CONNECT is answered (ADR-0117 decisions 0 and 1; WTH3 3.1 and 3.2), over the
/// in-memory QUIC test connection, every client byte written from the specifications.
/// </summary>
[TestClass]
public sealed class WebTransportConnectHandlerTests
{
    private const ulong H3RequestIncomplete = 0x10d;
    private const ulong H3RequestRejected = 0x10b;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeSessionAsync_ConnectToTheAcceptedPath_IsAnswered200AndTheStreamStaysOpen()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
        Assert.HasCount(1, response.Fields, "WTH3 3.2: 200 and no other field.");
        Assert.IsFalse(response.Fin, "A 2xx establishes the session; the CONNECT stream stays open.");
        await UnitTestWebTransport.WaitForNoteAsync(log, "WebTransport session 0 on /echo was accepted.", Token);
    }

    [TestMethod]
    [DataRow("\"chat\", \"echo\"", DisplayName = "Well-formed structured-field list")]
    [DataRow("chat, echo;q=1", DisplayName = "Well-formed list with a parameter")]
    public async Task ServeSessionAsync_ConnectWithWellFormedWtAvailableProtocols_IsAnswered200WithNoWtProtocol(string value)
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echo", ("wt-available-protocols", value));

        Assert.AreEqual("200", response.Status);
        Assert.HasCount(1, response.Fields, "WTH3 3.3: the server selects no protocol, so no WT-Protocol field.");
        Assert.IsFalse(response.Fin);
    }

    [TestMethod]
    [DataRow("\"unterminated", DisplayName = "Unterminated string")]
    [DataRow("(((", DisplayName = "Unbalanced inner list")]
    [DataRow(",,,", DisplayName = "Empty members")]
    public async Task ServeSessionAsync_ConnectWithMalformedWtAvailableProtocols_IsIgnoredAndAnswered200WithNoWtProtocol(string value)
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echo", ("wt-available-protocols", value));

        Assert.AreEqual("200", response.Status);
        Assert.HasCount(1, response.Fields, "WTH3 3.3: a malformed field is ignored; no WT-Protocol is sent.");
        Assert.IsFalse(response.Fin);
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectBelowTheAcceptedPathFromTheOwnOrigin_IsAnswered200()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echo/room?x=1", ("origin", "https://127.0.0.1:18050"));

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectToAnotherPath_IsAnswered405WithAllowConnectAndFin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echoes");
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("405", response.Status);
        CollectionAssert.AreEqual(new[] { "allow: CONNECT" }, response.RegularFields);
        Assert.IsEmpty(client.Response(0).Body);
        await UnitTestWebTransport.WaitForNoteAsync(log, "WebTransport CONNECT 0 to /echoes was answered 405.", Token);
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectFromAnotherOrigin_IsAnswered403AndFin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echo", ("origin", "https://elsewhere.example"));
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("403", response.Status);
        Assert.IsEmpty(response.RegularFields);
    }

    [TestMethod]
    [DataRow("AC7CF00001", DisplayName = "No SETTINGS_H3_DATAGRAM")]
    [DataRow("3301", DisplayName = "No SETTINGS_WT_ENABLED")]
    [DataRow("3300AC7CF00001", DisplayName = "SETTINGS_H3_DATAGRAM = 0")]
    public async Task ServeSessionAsync_ClientSettingsLackARequirement_ClosesTheConnectionWithRequirementsNotMet(string settingsHex)
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, clientSettings: UnitTestWebTransport.Settings(settingsHex));

        client.Send(0, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(WebTransportHttp3Codes.RequirementsNotMet, client.CloseCode, "WTH3 3.1: the whole connection closes WT_REQUIREMENTS_NOT_MET.");
        Assert.IsNull(client.ResetCode(0), "The CONNECT stream is not reset on its own.");
    }

    [TestMethod]
    public async Task ServeSessionAsync_ClientWithoutMaxDatagramFrameSize_ClosesTheConnectionWithRequirementsNotMet()
    {
        using var client = new Http3TestQuicClient();
        await UnitTestWebTransport.StartAsync(client, Token);

        client.Send(0, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(WebTransportHttp3Codes.RequirementsNotMet, client.CloseCode, "WTH3 3.1: an absent max_datagram_frame_size is not above 0.");
        Assert.IsNull(client.ResetCode(0), "The CONNECT stream is not reset on its own.");
    }

    [TestMethod]
    public async Task ServeSessionAsync_ClientWithMaxDatagramFrameSizeZero_ClosesTheConnectionWithRequirementsNotMet()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientRefusingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        client.Send(0, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.CloseCode is not null, Token);

        Assert.AreEqual(WebTransportHttp3Codes.RequirementsNotMet, client.CloseCode, "WTH3 3.1: a max_datagram_frame_size of 0 is not above 0.");
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectWithAnHttpScheme_IsAnswered400AndFin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        client.Send(0, client.Headers([(":method", "CONNECT"), (":protocol", "webtransport-h3"), (":scheme", "http"), (":authority", "127.0.0.1:18050"), (":path", "/echo")]));
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("400", client.Response(0).Status);
        Assert.IsEmpty(client.Response(0).RegularFields);
        Assert.IsEmpty(client.Response(0).Body);
    }

    [TestMethod]
    public async Task ServeSessionAsync_ClientSettingsNeverArrive_ResetsTheConnectWithRequestIncompleteAfterTheHeadTimeout()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (_, time) = await UnitTestWebTransport.StartAsync(client, Token, openControlStream: false, limits: ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromSeconds(5) });

        client.Send(0, UnitTestWebTransport.Connect(client));
        await UnitTestWebTransport.AdvanceUntilAsync(client, time, () => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(H3RequestIncomplete, client.ResetCode(0));
        Assert.IsEmpty(client.StreamSent(0).Data, "WTH3 3.1: nothing is answered before the client's SETTINGS.");
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectBeforeTheClientSettings_IsAnsweredOnceTheyArrive()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, openControlStream: false);

        client.Send(0, UnitTestWebTransport.Connect(client));
        client.Send(Http3TestQuicClient.ControlStreamId, [0x00, .. UnitTestWebTransport.WebTransportSettings]);
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0, Token);

        Assert.AreEqual("200", client.Response(0).Status);
    }

    [TestMethod]
    public async Task ServeSessionAsync_SecondSessionWithoutFlowControl_IsResetRequestRejected()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);

        client.Send(4, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.ResetCode(4) is not null && client.StopSendingCode(4) is not null, Token);

        Assert.AreEqual(H3RequestRejected, client.ResetCode(4), "WTH3 5.1: one session at a time without flow control.");
        Assert.AreEqual(H3RequestRejected, client.StopSendingCode(4));
        Assert.IsEmpty(client.StreamSent(4).Data);
    }

    [TestMethod]
    public async Task ServeSessionAsync_SeventeenthSessionWithFlowControl_IsResetRequestRejected()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, clientSettings: UnitTestWebTransport.FlowControlSettings());

        for (ulong stream = 0; stream < 64; stream += 4)
        {
            client.Send(stream, UnitTestWebTransport.Connect(client));
        }

        await client.UntilAsync(() => Enumerable.Range(0, 16).All(index => client.StreamSent((ulong)index * 4).Data.Length > 0), Token);
        client.Send(64, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.ResetCode(64) is not null, Token);

        Assert.IsTrue(Enumerable.Range(0, 16).All(index => client.Response((ulong)index * 4).Status == "200"), "WTH3 5.2: 16 sessions at a time with flow control.");
        Assert.AreEqual(H3RequestRejected, client.ResetCode(64));
    }

    [TestMethod]
    public async Task ServeSessionAsync_SessionEnded_FreesItsPlaceForTheNextConnect()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        client.Send(0, [], fin: true);
        await client.UntilAsync(() => log.Notes.Contains("WebTransport session 0 has ended."), Token);

        client.Send(4, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.StreamSent(4).Data.Length > 0, Token);

        Assert.AreEqual("200", client.Response(4).Status);
    }

    [TestMethod]
    public async Task ServeSessionAndServeStreamWithoutSession_NullArguments_Throw()
    {
        var context = new ExchangeContext(1, new ListenUrl("webtransport", "127.0.0.1", 1), new System.Net.IPEndPoint(0, 1), new System.Net.IPEndPoint(0, 2), new RecordingExchangeLog(), TimeProvider.System, CancellationToken.None);
        var handler = new WebTransportConnectHandler("/", new WebTransportConnectAuthentication(new AnonymousAuthenticationPolicy().StartHttpConnection(null), Token), WebTransportFlowControlSettings.Default, new WebTransportSessionDirectory(context), context);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => handler.ServeSessionAsync(null!, Token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => handler.ServeStreamWithoutSessionAsync(null!, Token));
        Assert.AreEqual("webtransport-h3", handler.Protocol);
        Assert.AreEqual(0x41UL, handler.BidirectionalStreamSignal);
        Assert.AreEqual(0x54UL, handler.UnidirectionalStreamType);
    }
}
