using System.Net;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// Extended <c>CONNECT</c> (RFC 8441, ADR-0227 decision 1, BL-2779): frames written by hand from RFC 8441
/// sections 3 to 5, and the example of section 5.1, through the connection with a handler of the test's own.
/// </summary>
[TestClass]
public sealed class Http2ExtendedConnectTests
{
    public TestContext TestContext { get; set; } = null!;

    // RFC 8441 section 3: SETTINGS_ENABLE_CONNECT_PROTOCOL is identifier 0x8, value 1; RFC 9113 section 6.5.1 gives the entry as 2 + 4 bytes.
    [TestMethod]
    public async Task ServeAsync_WithAHandler_SendsEnableConnectProtocolOneAfterTheOtherSettings()
    {
        var connection = new InMemoryConnection([Http2TestClient.Start()]);

        await Serve(connection, new TestHandler()).ServeAsync();

        byte[] defaults = Http2TestClient.DefaultServerSettings;
        byte[] expected = [.. defaults[..2], 0x12, .. defaults[3..], 0x00, 0x08, 0x00, 0x00, 0x00, 0x01];
        CollectionAssert.AreEqual(expected, connection.WrittenBytes[..expected.Length]);
    }

    [TestMethod]
    public async Task ServeAsync_WithNoHandler_SendsTheSettingsItAlwaysDid()
    {
        var connection = new InMemoryConnection([Http2TestClient.Start()]);

        await Serve(connection).ServeAsync();

        var first = Http2TestClient.DefaultServerSettings;
        CollectionAssert.AreEqual(first, connection.WrittenBytes[..first.Length]);
    }

    [TestMethod]
    public async Task ServeUpgradedAsync_WithAHandler_SendsEnableConnectProtocolOne()
    {
        var connection = new InMemoryConnection([Http2TestClient.Start()]);
        var head = new Http2RequestHead("GET", "/", "127.0.0.1:18050", [], ContentLength: null, ExpectsContinue: false);

        await Serve(connection, new TestHandler()).ServeUpgradedAsync(head, []);

        var settings = (Http2SettingsFrame)Http2TestClient.Frames(connection.WrittenBytes)[0];
        Assert.IsTrue(settings.Settings.Contains(new Http2Setting(Http2SettingIdentifier.EnableConnectProtocol, 1)));
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolWithNoHandler_IsAStreamErrorProtocolErrorAsBefore()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, ConnectFields(), endStream: false))]);

        await Serve(connection).ServeAsync();

        Assert.AreEqual(Http2ErrorCode.ProtocolError, Http2TestClient.Responses(connection.WrittenBytes)[1].ResetCode);
    }

    // RFC 8441 section 5.1, whole: the client's HEADERS, the server's 200 with the chosen subprotocol, then DATA each way.
    [TestMethod]
    public async Task ServeAsync_Rfc8441Example_ReachesTheHandlerAnsweredAndCarriesDataBothWays()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(),
            client.Headers(1, ConnectFields(), endStream: false),
            Http2TestClient.Data(1, "WebSocket Data", endStream: false),
            Http2TestClient.Data(1, "More", endStream: true))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        var head = handler.Head!;
        Assert.AreEqual("CONNECT", head.Method);
        Assert.AreEqual("websocket", head.Protocol);
        Assert.AreEqual("https", head.Scheme);
        Assert.AreEqual("/chat", head.Target);
        Assert.AreEqual("server.example.com", head.Authority);
        Assert.AreEqual("chat, superchat", head.Fields.Single(field => field.Key == "sec-websocket-protocol").Value);
        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("chat", response.Fields.Single(field => field.Name == "sec-websocket-protocol").Value);
        Assert.AreEqual("WebSocket DataMore", response.BodyText);
        Assert.IsTrue(response.EndedOnData);
        Assert.IsNull(response.ResetCode);
        Assert.IsFalse(handler.RequestEndedEarly);
        Assert.IsTrue(Http2TestClient.Frames(connection.WrittenBytes).Any(frame => frame is Http2WindowUpdateFrame { StreamId: 1 }));
    }

    [TestMethod]
    public async Task ServeAsync_TwoSessionsOnTwoStreams_AreServedSideBySide()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(),
            client.Headers(1, ConnectFields(), endStream: false),
            client.Headers(3, ConnectFields(), endStream: false),
            Http2TestClient.Data(3, "three", endStream: true),
            Http2TestClient.Data(1, "one", endStream: true))]);

        await Serve(connection, new TestHandler()).ServeAsync();

        var responses = Http2TestClient.Responses(connection.WrittenBytes);
        Assert.AreEqual("one", responses[1].BodyText);
        Assert.AreEqual("three", responses[3].BodyText);
    }

    [TestMethod]
    public async Task ServeAsync_HandlerWritingPastTheClientsWindow_WaitsForItAndThenWritesIt()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 4)),
            client.Headers(1, ConnectFields(), endStream: false),
            Http2TestClient.Data(1, "0123456789", endStream: true),
            Http2TestClient.Frame(new Http2WindowUpdateFrame(1, 100)))]);

        await Serve(connection, new TestHandler()).ServeAsync();

        Assert.AreEqual("0123456789", Http2TestClient.Responses(connection.WrittenBytes)[1].BodyText);
    }

    [TestMethod]
    public async Task ServeAsync_HandlerWritingPastTheClientsWindowItNeverGrows_IsHeldToTheWindow()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 4)),
            client.Headers(1, ConnectFields(), endStream: false),
            Http2TestClient.Data(1, "0123456789", endStream: true))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        Assert.IsLessThanOrEqualTo(4, Http2TestClient.Responses(connection.WrittenBytes)[1].Body.Count);
        Assert.IsInstanceOfType<IOException>(handler.WriteFailure);
    }

    [TestMethod]
    public async Task ServeAsync_ClientEndsItsHalfFirst_TheHandlersReadEndsAndItClosesOrderly()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, ConnectFields(), endStream: true))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.IsTrue(response.EndedOnData);
        Assert.IsFalse(handler.RequestEndedEarly);
    }

    [TestMethod]
    public async Task ServeAsync_ClientResetsTheStream_AbortsTheHandlersRead()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(),
            client.Headers(1, ConnectFields(), endStream: false),
            Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        Assert.IsTrue(handler.RequestEndedEarly);
        Assert.IsFalse(Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2RstStreamFrame>().Any());
    }

    // The reader thread cancels the stream's token while the handler waits on it, so whatever the handler reads once
    // woken must already be set: a registration on the token runs inside that cancellation, the earliest it can (BL-3019).
    [TestMethod]
    public async Task ServeAsync_ClientResetsTheStream_HasTheBodyEndedEarlyByTheTimeTheTokenCancels()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(
            Http2TestClient.Settings(),
            client.Headers(1, ConnectFields(), endStream: false),
            Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        Assert.IsTrue(handler.RequestEndedEarlyWhenCancelled);
    }

    [TestMethod]
    public async Task ServeAsync_HandlerClosingFirstOrderly_EndsItsHalfWithEndStream()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, ConnectFields(), endStream: false))]);

        await Serve(connection, new TestHandler(TestMode.CloseAtOnce)).ServeAsync();

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.IsTrue(response.EndedOnData);
        Assert.AreEqual(Http2ErrorCode.NoError, response.ResetCode);
    }

    [TestMethod]
    public async Task ServeAsync_HandlerAborting_WritesRstStreamCancel()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, ConnectFields(), endStream: false))]);

        await Serve(connection, new TestHandler(TestMode.Abort)).ServeAsync();

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual(Http2ErrorCode.Cancel, response.ResetCode);
        Assert.IsFalse(response.EndedOnData);
    }

    // RFC 8441 section 4: :scheme and :path MUST be included; section 5: :authority is required on every request.
    [TestMethod]
    [DataRow(":path")]
    [DataRow(":scheme")]
    [DataRow(":authority")]
    public async Task ServeAsync_ExtendedConnectMissingAPseudoHeader_IsAStreamErrorProtocolError(string missing)
    {
        var client = new Http2TestClient();
        var fields = ConnectFields().Where(field => field.Name != missing).ToArray();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, fields, endStream: false), client.Get(3))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        var responses = Http2TestClient.Responses(connection.WrittenBytes);
        Assert.AreEqual(Http2ErrorCode.ProtocolError, responses[1].ResetCode);
        Assert.IsNull(handler.Head);
        Assert.IsNull(Http2TestClient.GoAway(connection.WrittenBytes));
    }

    // RFC 8441 section 5: Connection and Upgrade MUST NOT be included (RFC 9113 section 8.2.2 makes them malformed).
    [TestMethod]
    [DataRow("connection", "Upgrade")]
    [DataRow("upgrade", "websocket")]
    public async Task ServeAsync_ExtendedConnectWithAnUpgradeField_IsAStreamErrorProtocolError(string name, string value)
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, [.. ConnectFields(), new(name, value)], endStream: false))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        Assert.AreEqual(Http2ErrorCode.ProtocolError, Http2TestClient.Responses(connection.WrittenBytes)[1].ResetCode);
        Assert.IsNull(handler.Head);
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolOnAGet_IsAStreamErrorProtocolError()
    {
        var client = new Http2TestClient();
        var fields = ConnectFields().Select(field => field.Name == ":method" ? new HpackHeaderField(":method", "GET") : field).ToArray();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, fields, endStream: false))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        Assert.AreEqual(Http2ErrorCode.ProtocolError, Http2TestClient.Responses(connection.WrittenBytes)[1].ResetCode);
        Assert.IsNull(handler.Head);
    }

    // RFC 9220 section 3 (applied to HTTP/2 by ADR-0227 decision 2): a :protocol no handler names is 501, no body.
    [TestMethod]
    public async Task ServeAsync_ProtocolNoHandlerNames_IsAnswered501WithContentLengthZero()
    {
        var client = new Http2TestClient();
        var fields = ConnectFields().Select(field => field.Name == ":protocol" ? new HpackHeaderField(":protocol", "connect-udp") : field).ToArray();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Headers(1, fields, endStream: false))]);
        var handler = new TestHandler();

        await Serve(connection, handler).ServeAsync();

        var response = Http2TestClient.Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("501", response.Status);
        Assert.AreEqual("0", response.Fields.Single(field => field.Name == "content-length").Value);
        Assert.IsTrue(response.EndedOnHeaders);
        Assert.IsNull(handler.Head);
    }

    [TestMethod]
    public void Constructor_TwoHandlersForOneProtocol_Throws()
    {
        var connection = new InMemoryConnection([]);

        Assert.ThrowsExactly<ArgumentException>(() => Serve(connection, new TestHandler(), new TestHandler()));
    }

    [TestMethod]
    public async Task ServeAsync_ARequestWithNoProtocol_StillGoesToTheStreamHandler()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1))]);
        var extended = new TestHandler();

        await Serve(connection, extended).ServeAsync();

        Assert.IsNull(extended.Head);
        Assert.AreEqual("204", Http2TestClient.Responses(connection.WrittenBytes)[1].Status);
    }

    // RFC 8441 section 5.1.
    private static HpackHeaderField[] ConnectFields() =>
    [
        new(":method", "CONNECT"),
        new(":protocol", "websocket"),
        new(":scheme", "https"),
        new(":path", "/chat"),
        new(":authority", "server.example.com"),
        new("sec-websocket-protocol", "chat, superchat"),
        new("sec-websocket-extensions", "permessage-deflate"),
        new("sec-websocket-version", "13"),
        new("origin", "http://www.example.com"),
    ];

    private Http2ConnectionServer Serve(InMemoryConnection connection, params TestHandler[] handlers) => new(
        new NoContentHandler(),
        new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            TimeProvider.System,
            TestContext.CancellationToken),
        connection,
        handlers);

    private enum TestMode
    {
        Echo,
        CloseAtOnce,
        Abort,
    }

    private sealed class NoContentHandler : IHttp2StreamHandler
    {
        public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken) =>
            stream.WriteHeadersAsync([new HpackHeaderField(":status", "204")], endStream: true);
    }

    // Answers 200 with the chosen subprotocol, then echoes each piece of DATA until the client ends its half.
    private sealed class TestHandler(TestMode mode = TestMode.Echo) : IHttp2ExtendedConnectHandler
    {
        public string Protocol => "websocket";

        public Http2RequestHead? Head { get; private set; }

        public bool RequestEndedEarly { get; private set; }

        public bool? RequestEndedEarlyWhenCancelled { get; private set; }

        public Exception? WriteFailure { get; private set; }

        public async Task ServeSessionAsync(Http2ExtendedConnectSession session, CancellationToken cancellationToken)
        {
            Head = session.Head;
            var stream = session.RequestStream;
            using var registration = cancellationToken.Register(() => RequestEndedEarlyWhenCancelled = stream.HasRequestBodyEndedEarly);
            await stream.WriteHeadersAsync([new(":status", "200"), new("sec-websocket-protocol", "chat")], endStream: false);
            if (mode == TestMode.Abort)
            {
                await stream.ResetAsync(Http2ErrorCode.Cancel, "the test's abort");

                return;
            }

            if (mode == TestMode.CloseAtOnce)
            {
                await stream.WriteDataAsync(Array.Empty<byte>(), endStream: true);

                return;
            }

            await EchoAsync(stream, cancellationToken);
            RequestEndedEarly = stream.HasRequestBodyEndedEarly;
        }

        private async Task EchoAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            try
            {
                while (await stream.ReadBodyAsync(cancellationToken) is { } piece)
                {
                    await stream.WriteDataAsync(piece, endStream: false);
                }

                if (!stream.HasRequestBodyEndedEarly)
                {
                    await stream.WriteDataAsync(Array.Empty<byte>(), endStream: true);
                }
            }
            catch (IOException failure)
            {
                WriteFailure = failure;
            }
            catch (OperationCanceledException)
            {
                // The client reset the stream: the handler's token is the stream's.
            }
        }
    }
}
