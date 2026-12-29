using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Surl.Api;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The Surly book's recipe "ws-extended-connect-open-a-websocket-over-http2-from-an-agent" (BL-2901), proved through
/// <c>start_server</c> alone, with no HTTP/2 front fixture in front of it. The recipe starts a WebSocket server on a free port
/// serving <c>hello.txt</c> (<c>files</c>) or echoing (<c>--ws-echo --idle-timeout 1</c>), and an agent opens the WebSocket by extended
/// CONNECT (RFC 8441 section 4 over HTTP/2, RFC 9220 over HTTP/3, the WebSocket frames of RFC 6455). A fake client sends those frames,
/// written from the RFCs, and <c>get_exchanges</c>, <c>get_events</c> and <c>wait_for_event</c> show the tunnelled exchange.
/// </summary>
[TestClass]
public sealed class SurlyRecipeWsExtendedConnectTests
{
    private const string HelloFile = "hello from surl\n";
    private const string EchoedMessage = "hello, surl";

    // Ends a hang only: a starved machine must never reach it (BL-3074).
    private static readonly TimeSpan Http3HangLimit = TimeSpan.FromMinutes(2);

    public TestContext TestContext { get; set; } = null!;

    // RFC 9113 section 4.1: one frame, on stream 1 (stream 0 for the connection's own SETTINGS).
    private static byte[] Http2Frame(byte type, byte flags, byte[] payload, byte streamId = 1) =>
        [0, (byte)(payload.Length >> 8), (byte)payload.Length, type, flags, 0, 0, 0, streamId, .. payload];

    // RFC 7541 section 6.2.2: a literal field without indexing, new name, neither string Huffman coded.
    private static byte[] HpackLiteral(string name, string value) =>
        [0, (byte)name.Length, .. Encoding.ASCII.GetBytes(name), (byte)value.Length, .. Encoding.ASCII.GetBytes(value)];

    // RFC 8441 section 4 (over HTTP/2) and RFC 9220 section 3 (over HTTP/3): CONNECT with :protocol websocket, :scheme, :path and :authority.
    private static IEnumerable<(string Name, string Value)> ExtendedConnectFields(string scheme, string path) =>
    [
        (":method", "CONNECT"), (":protocol", "websocket"), (":scheme", scheme), (":path", path), (":authority", "127.0.0.1"),
        ("sec-websocket-version", "13"),
    ];

    // RFC 6455 section 5.2: a final, masked text frame.
    private static byte[] MaskedTextMessage(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        byte[] mask = [1, 2, 3, 4];
        return [0x81, (byte)(0x80 | payload.Length), .. mask, .. payload.Select((value, index) => (byte)(value ^ mask[index % 4]))];
    }

    // What the recipe's start_server call passes: a ws listen URL on port 0, hello.txt as a file, and (the echo case) --ws-echo --idle-timeout 1;
    // the new arguments are --ws-extended-connect and, for HTTP/3, the https listener of --http3.
    private static string StartArguments(string version, bool isEcho)
    {
        var arguments = new List<string>();
        if (isEcho)
        {
            arguments.AddRange(["--ws-echo", "--idle-timeout", "1"]);
        }

        arguments.AddRange(["--ws-extended-connect", version]);
        if (version == "h3")
        {
            arguments.AddRange(["--http3", "--self-signed"]);
        }

        return JsonSerializer.Serialize(new
        {
            listen_urls = version == "h3" ? new[] { "ws://127.0.0.1:0", "https://127.0.0.1:0" } : ["ws://127.0.0.1:0"],
            files = new Dictionary<string, string> { ["hello.txt"] = HelloFile },
            arguments,
        });
    }

    // The client holds the connection open, sends the preface, SETTINGS and the extended CONNECT (and the message when echoing), waits for
    // the text it expects in what the server tunnels back, then half-closes so the exchange ends and get_exchanges can show it.
    private async Task<string> ExchangeOverHttp2Async(bool isEcho, string path, string expectedText, string expectedInExchanges)
    {
        var connection = new LiveFakeConnection();
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var started = await McpTestHost.CallAsync(host.StartServer, StartArguments("h2", isEcho), TestContext.CancellationToken);
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());

        connection.Send([
            .. Encoding.ASCII.GetBytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"),
            .. Http2Frame(4, 0, [], streamId: 0),
            .. Http2Frame(1, 4, [.. ExtendedConnectFields("http", path).SelectMany(field => HpackLiteral(field.Name, field.Value))]),
            .. isEcho ? Http2Frame(0, 0, MaskedTextMessage(EchoedMessage)) : [],
        ]);
        await connection.WaitForOutputAsync(expectedText, 0, TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        connection.Close();
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);
        var events = await McpTestHost.CallAsync(host.GetEvents, """{"server_id": "s1", "kinds": ["web_socket_opened"]}""", TestContext.CancellationToken);

        StringAssert.Contains(SentToTheClient(exchanges.StructuredContent!.Value), expectedInExchanges);
        return events.StructuredContent!.Value.GetRawText();
    }

    // get_exchanges gives each chunk's bytes as base64.
    private static string SentToTheClient(JsonElement exchanges)
    {
        var exchange = Assert.ContainsSingle(exchanges.GetProperty("exchanges").EnumerateArray());

        return string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => Encoding.Latin1.GetString(Convert.FromBase64String(chunk.GetProperty("data").GetString()!))));
    }

    [TestMethod]
    public async Task StartServer_ExtendedConnectOverHttp2ForTheFile_GetExchangesShowsTheTunnelledMessageAndTheWebSocketOpenedOverHttp2()
    {
        var events = await ExchangeOverHttp2Async(isEcho: false, "/hello.txt", "hello from surl", "hello from surl");

        StringAssert.Contains(events, "\"http_version\":\"2\"");
    }

    [TestMethod]
    public async Task StartServer_ExtendedConnectOverHttp2ToTheEchoServer_GetExchangesShowsTheMessageEchoedBack()
    {
        var events = await ExchangeOverHttp2Async(isEcho: true, "/", EchoedMessage, EchoedMessage);

        StringAssert.Contains(events, "\"http_version\":\"2\"");
    }

    [TestMethod]
    public async Task StartServer_ExtendedConnectOverHttp3ToTheEchoServer_WaitForEventShowsTheWebSocketOpenedOverHttp3AndTheMessageIsEchoed()
    {
        using var client = new Http3TestQuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var clock = new ManualTimeProvider();
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { DatagramFlows = flows }, timeProvider: clock);
        await using var stopping = new StopsServerByMovingItsClock(host, clock);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);

        var started = await McpTestHost.CallAsync(host.StartServer, StartArguments("h3", isEcho: true), TestContext.CancellationToken);
        await client.OpenAsync(patience.Token);
        client.Send(
            0,
            [
                .. client.Headers([.. ExtendedConnectFields("https", "/")]),
                .. Http3TestQuicClient.Frame(0, MaskedTextMessage(EchoedMessage)),
            ]);
        var opened = await McpTestHost.CallAsync(
            host.WaitForEvent, """{"server_id": "s1", "kinds": ["web_socket_opened"], "timeout_ms": 30000}""", patience.Token);
        await client.UntilAsync(() => Encoding.UTF8.GetString([.. client.Response(0).Body]).Contains(EchoedMessage, StringComparison.Ordinal), patience.Token);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.AreEqual("3", opened.StructuredContent!.Value.GetProperty("event").GetProperty("http_version").GetString());
        Assert.AreEqual("200", client.Response(0).Status);
    }

    [TestMethod]
    public async Task StartServer_ExtendedConnectOverHttp3ForTheFile_TheWebSocketCarriesTheFileAsOneMessage()
    {
        using var client = new Http3TestQuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var clock = new ManualTimeProvider();
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { DatagramFlows = flows }, timeProvider: clock);
        await using var stopping = new StopsServerByMovingItsClock(host, clock);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(Http3HangLimit);

        var started = await McpTestHost.CallAsync(host.StartServer, StartArguments("h3", isEcho: false), TestContext.CancellationToken);
        await client.OpenAsync(patience.Token);
        client.Send(0, client.Headers([.. ExtendedConnectFields("https", "/hello.txt")]));
        await client.UntilAsync(() => Encoding.UTF8.GetString([.. client.Response(0).Body]).Contains("hello from surl", StringComparison.Ordinal), patience.Token);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.AreEqual("200", client.Response(0).Status);
    }
}
