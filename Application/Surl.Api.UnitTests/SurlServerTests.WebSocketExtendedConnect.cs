using System.Text;
using System.Threading.Channels;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2782 (ADR-0227 decision 3): SurlServerOptions.WebSocketExtendedConnect reaches the WebSocket server through the fake listener. A client
// speaking HTTP/2 prior knowledge (RFC 9113 section 3.4's preface, then RFC 8441 section 5's extended CONNECT) opens a WebSocket and gets
// its message echoed, and HTTP/1.1 Upgrade still works on the same listen URL.
public sealed partial class SurlServerTests
{
    private static readonly byte[] Http2Preface = Encoding.ASCII.GetBytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n");

    // RFC 8441 section 3: SETTINGS_ENABLE_CONNECT_PROTOCOL (0x8) with value 1, as ASCII control characters.
    private const string EnableConnectProtocolSetting = "\0\b\0\0\0\u0001";

    // One HTTP/2 frame (RFC 9113 section 4.1) on stream 1 unless it is the connection's own.
    private static byte[] Http2Frame(byte type, byte flags, int streamId, byte[] payload) =>
    [
        (byte)(payload.Length >> 16), (byte)(payload.Length >> 8), (byte)payload.Length, type, flags,
        (byte)(streamId >> 24), (byte)(streamId >> 16), (byte)(streamId >> 8), (byte)streamId, .. payload,
    ];

    // RFC 7541 section 6.2.2: a literal field without indexing, new name, neither string Huffman coded.
    private static byte[] HpackLiteral(string name, string value) =>
        [0, (byte)name.Length, .. Encoding.ASCII.GetBytes(name), (byte)value.Length, .. Encoding.ASCII.GetBytes(value)];

    private static byte[] ExtendedConnectHeaders(string scheme) =>
    [
        .. HpackLiteral(":method", "CONNECT"), .. HpackLiteral(":protocol", "websocket"), .. HpackLiteral(":scheme", scheme),
        .. HpackLiteral(":path", "/"), .. HpackLiteral(":authority", "127.0.0.1"), .. HpackLiteral("sec-websocket-version", "13"),
    ];

    private static byte[] MaskedTextMessage(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        byte[] mask = [1, 2, 3, 4];
        return [0x81, (byte)(0x80 | payload.Length), .. mask, .. payload.Select((value, index) => (byte)(value ^ mask[index % 4]))];
    }

    [TestMethod]
    public async Task WebSocketExtendedConnectH2_AnExtendedConnectOverPriorKnowledge_OpensAWebSocketAndEchoesAMessage()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("ws://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.WebSocketEcho = true;
        options.WebSocketExtendedConnect.Add("h2");
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var connection = new LiveFakeConnection();
        seams.ListenerFactory.Accept("ws", connection);

        connection.Send([
            .. Http2Preface,
            .. Http2Frame(4, 0, 0, []),
            .. Http2Frame(1, 4, 1, ExtendedConnectHeaders("http")),
            .. Http2Frame(0, 0, 1, MaskedTextMessage("echo-me")),
        ]);
        await connection.WaitForOutputAsync("echo-me", 0, ExchangeTimeLimit, TestContext.CancellationToken);
        var opened = Assert.ContainsSingle(server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.WebSocketOpened }).OfType<WebSocketOpenedEvent>());

        StringAssert.Contains(connection.WrittenToClient, EnableConnectProtocolSetting);
        Assert.AreEqual("2", opened.HttpVersion);
        connection.Close();
    }

    [TestMethod]
    public async Task WebSocketExtendedConnectH3_AnExtendedConnectOnTheHttp3Listener_OpensAWebSocketAndEchoesAMessage()
    {
        using var client = new Http3TestQuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var options = ApiTestSeams.Options("ws://127.0.0.1:0", "https://127.0.0.1:0");
        options.SelfSigned = true;
        options.AllowAnonymous = true;
        options.WebSocketEcho = true;
        options.WebSocketExtendedConnect.Add("h3");
        options.RecordExchanges = true;
        options.AdditionalArguments.Add("--http3");
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);
        var clock = new ManualTimeProvider();
        options.TimeProvider = clock;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await using var stopping = new StopsServerByMovingItsClock(server, clock);
        await client.OpenAsync(patience.Token);
        client.Send(
            0,
            [
                .. client.Headers(
                    (":method", "CONNECT"), (":protocol", "websocket"), (":scheme", "https"), (":authority", "127.0.0.1:18050"),
                    (":path", "/"), ("sec-websocket-version", "13")),
                .. Http3TestQuicClient.Frame(0, MaskedTextMessage("echo-me")),
            ]);
        await client.UntilAsync(() => Encoding.UTF8.GetString([.. client.Response(0).Body]).Contains("echo-me", StringComparison.Ordinal), patience.Token);
        var opened = Assert.ContainsSingle(server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.WebSocketOpened }).OfType<WebSocketOpenedEvent>());

        Assert.AreEqual("200", client.Response(0).Status);
        Assert.AreEqual("3", opened.HttpVersion);
    }

    [TestMethod]
    public async Task WebSocketExtendedConnectH2_AnHttp11Upgrade_StillOpensAWebSocketOnTheSameListenUrl()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("ws://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.WebSocketEcho = true;
        options.WebSocketExtendedConnect.Add("h2");
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = Encoding.UTF8.GetString(await ServeBytesAsync(seams, "ws", WebSocketClientBytes(null, "echo-me")));

        StringAssert.StartsWith(reply, "HTTP/1.1 101 Switching Protocols\r\n");
        StringAssert.Contains(reply, "echo-me");
        var opened = Assert.ContainsSingle(server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.WebSocketOpened }).OfType<WebSocketOpenedEvent>());
        Assert.AreEqual("1.1", opened.HttpVersion);
    }
}
