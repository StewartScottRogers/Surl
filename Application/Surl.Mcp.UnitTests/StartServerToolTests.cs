using System.Text;
using System.Text.Json;
using Surl.Api;
using Surl.McpServing;
using Surl.ObliviousHttp;
using Surl.Output;
using Surl.Protocol.Http;

namespace Surl.Mcp;

[TestClass]
public sealed class StartServerToolTests
{
    private static readonly string BoundHttpUrl = $"http://127.0.0.1:{FakeListenerFactory.BoundPort}/";

    public TestContext TestContext { get; set; } = null!;

    // BL-2735 (ADR-0222 decision 6): the --odoh-* options travel in start_server's arguments and get_exchanges shows the exchange.
    [TestMethod]
    public async Task StartServer_OdohTargetInArguments_ServesTheConfigsGetExchangesShows()
    {
        var connection = new FakeConnection(
            Encoding.ASCII.GetBytes("GET /.well-known/odohconfigs HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"), carriesTls: true);
        await using var host = new McpTestHost(
            listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection }, areExtensionsTurnedOn: true);
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "dns://127.0.0.1:0" },
            arguments = new[]
            {
                "--allow-anonymous", "--self-signed", "--dns-transport", "https", "--odoh-target", "--odoh-seed", "1", "--odoh-proxy",
                "--odoh-proxy-insecure",
            },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 200");
    }

    // BL-2735: a proxy started through start_server relays to a real target instance; get_exchanges shows the proxy's exchange and the
    // target's own record shows the relayed one.
    [TestMethod]
    public async Task StartServer_OdohProxyInArguments_RelaysToTheTargetAndGetExchangesShowsTheProxyExchange()
    {
        var targetOptions = new SurlServerOptions { SelfSigned = true, AreExtensionsTurnedOn = true, RecordExchanges = true, AllowAnonymous = true, OdohTarget = true, OdohSeed = 1 };
        targetOptions.ListenUrls.Add("dns://127.0.0.1:0");
        targetOptions.AdditionalArguments.Add("--dns-transport");
        targetOptions.AdditionalArguments.Add("https");
        await using var target = await SurlServer.StartAsync(targetOptions, TestContext.CancellationToken);
        var request = Encoding.ASCII.GetBytes(
            $"POST /odoh-proxy?targethost=127.0.0.1:{target.BoundUrl.Port}&targetpath=/dns-query HTTP/1.1\r\nHost: x\r\n"
            + "Content-Type: application/oblivious-dns-message\r\nContent-Length: 3\r\nConnection: close\r\n\r\nabc");
        var connection = new FakeConnection(request, carriesTls: true);
        await using var host = new McpTestHost(
            listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection }, areExtensionsTurnedOn: true);
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "dns://127.0.0.1:0" },
            arguments = new[] { "--allow-anonymous", "--self-signed", "--dns-transport", "https", "--odoh-proxy", "--odoh-proxy-insecure" },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 ");
        Assert.IsTrue(target.Exchanges.Any(relayed => Encoding.Latin1.GetString(relayed.Received).StartsWith("POST /dns-query", StringComparison.Ordinal)));
    }

    // BL-2751 (ADR-0224 decision 7): the Privacy Pass options travel in start_server's arguments, a seed is not a path so it is not refused,
    // and get_exchanges shows the challenge the origin sent.
    [TestMethod]
    public async Task StartServer_PrivacyPassOptionsInArguments_GetExchangesShowsTheChallenge()
    {
        var connection = new FakeConnection(
            Encoding.ASCII.GetBytes("GET /hello.txt HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            arguments = new[]
            {
                "--allow-anonymous", "--privacy-pass-issuer", "--privacy-pass-issuer-name", "issuer.example", "--privacy-pass-seed", "1",
                "--require-private-token", "/hello.txt",
            },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 401");
        StringAssert.Contains(sent, "WWW-Authenticate: PrivateToken challenge=\"");
    }

    // BL-3075 (ADR-0237): --shutdown-grace travels in start_server's arguments; a value surl refuses is the tool's error.
    [TestMethod]
    [DataRow("0", false)]
    [DataRow("-1", true)]
    public async Task StartServer_ShutdownGraceInArguments_IsReadAsSurlReadsIt(string value, bool isError)
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            arguments = new[] { "--shutdown-grace", value },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);

        Assert.AreEqual(isError, started.IsError == true, started.TextContent.FirstOrDefault());
    }

    // BL-2742 (ADR-0223 decision 8): --dpop-required travels in start_server's arguments, and get_exchanges shows the 401 and its DPoP challenge.
    [TestMethod]
    public async Task StartServer_DpopRequiredInArguments_GetExchangesShowsTheChallenge()
    {
        var connection = new FakeConnection(
            Encoding.ASCII.GetBytes("GET /hello.txt HTTP/1.1\r\nHost: x\r\nAuthorization: Bearer t0ken\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            arguments = new[] { "--user", ":t0ken", "--allow-plaintext-auth", "--dpop-required" },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 401");
        StringAssert.Contains(sent, "WWW-Authenticate: DPoP");
    }
    // BL-2769 (ADR-0225 decision 6): --ws-subprotocol travels in start_server's arguments, and get_exchanges shows the 101 naming it.
    [TestMethod]
    public async Task StartServer_WsSubprotocolInArguments_GetExchangesShowsTheUpgradeNamingIt()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET / HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
            + "Sec-WebSocket-Version: 13\r\nSec-WebSocket-Protocol: graphql-transport-ws\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "ws://127.0.0.1:0" },
            arguments = new[] { "--allow-anonymous", "--ws-subprotocol", "graphql-transport-ws" },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 101");
        StringAssert.Contains(sent, "Sec-WebSocket-Protocol: graphql-transport-ws");
    }
    // BL-2782 (ADR-0227 decision 3): --ws-extended-connect h2 travels in start_server's arguments; a client speaking HTTP/2 prior knowledge
    // (RFC 9113's preface, then RFC 8441 section 5's extended CONNECT with literal HPACK fields) opens a WebSocket, and get_exchanges shows
    // the server's SETTINGS_ENABLE_CONNECT_PROTOCOL and the opened WebSocket event.
    [TestMethod]
    public async Task StartServer_WsExtendedConnectH2InArguments_GetExchangesShowsTheWebSocketOpenedOverHttp2()
    {
        static byte[] Frame(byte type, byte flags, byte[] payload) =>
            [0, (byte)(payload.Length >> 8), (byte)payload.Length, type, flags, 0, 0, 0, 1, .. payload];
        static byte[] Literal(string name, string value) =>
            [0, (byte)name.Length, .. Encoding.ASCII.GetBytes(name), (byte)value.Length, .. Encoding.ASCII.GetBytes(value)];
        var headers = new[]
        {
            ("method", "CONNECT"), ("protocol", "websocket"), ("scheme", "http"), ("path", "/"), ("authority", "127.0.0.1"), ("version", "13"),
        }.SelectMany(field => field.Item1 == "version" ? Literal("sec-websocket-version", field.Item2) : Literal(":" + field.Item1, field.Item2)).ToArray();
        var connection = new FakeConnection([
            .. Encoding.ASCII.GetBytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"), 0, 0, 0, 4, 0, 0, 0, 0, 0, .. Frame(1, 4, headers)]);
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "ws://127.0.0.1:0" },
            arguments = new[] { "--allow-anonymous", "--ws-echo", "--ws-extended-connect", "h2" },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);
        var events = await McpTestHost.CallAsync(host.GetEvents, """{"server_id": "s1", "kinds": ["web_socket_opened"]}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        Assert.IsFalse(sent.StartsWith("HTTP/1.1", StringComparison.Ordinal), sent);
        StringAssert.Contains(events.StructuredContent!.Value.GetRawText(), "\"http_version\":\"2\"");
    }

    // BL-2682 (ADR-0215 decision 7): the --ohttp-* options travel in start_server's arguments (a seed is not a path so it is not refused),
    // and get_exchanges shows the message/ohttp-res answer to a sealed request. A relay to a non-loopback gateway needs no second check
    // (Amendment 4): the start is accepted and the origin connector's loopback-only rule refuses the connection when a request comes.
    [TestMethod]
    public async Task StartServer_OhttpGatewayAndRelayInArguments_GetExchangesShowsTheSealedAnswer()
    {
        var gatewayKey = OhttpGatewayKey.Create(1, new SeededOhttpRandom(1));
        var sealedRequest = new ObliviousGatewayTestClient(gatewayKey).Seal(ObliviousGatewayTestClient.Get("/hello.txt"));
        var connection = new FakeConnection([
            .. Encoding.ASCII.GetBytes(
                $"POST /gateway HTTP/1.1\r\nHost: x\r\nContent-Type: message/ohttp-req\r\nContent-Length: {sealedRequest.Message.Length}\r\nConnection: close\r\n\r\n"),
            .. sealedRequest.Message]);
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            files = new { hello_txt = "hello" },
            arguments = new[]
            {
                "--allow-anonymous", "--ohttp-gateway", "/gateway", "--ohttp-seed", "1", "--ohttp-relay", "/relay=http://203.0.113.5:80/gateway",
            },
        }).Replace("hello_txt", "hello.txt", StringComparison.Ordinal);

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 200");
        StringAssert.Contains(sent, "message/ohttp-res");
    }

    // BL-2672 (ADR-0214 decision 9): --compression-dictionary travels in start_server's arguments; the dictionary and page are its files.
    // RFC 9842 section 2.2: Available-Dictionary is the SHA-256 of the dictionary as a Byte Sequence; section 6.2: Content-Encoding dcz.
    private async Task<string> SentByDictionaryExchangeAsync(string requestPath, string extraFields)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            $"GET {requestPath} HTTP/1.1\r\nHost: x\r\n{extraFields}Connection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            files = new { dict_bin = DictionaryText, page_html = PageText },
            arguments = new[] { "--allow-anonymous", "--compression-dictionary", "/dict.bin;match=/page.html;id=v1" },
        }).Replace("dict_bin", "dict.bin", StringComparison.Ordinal).Replace("page_html", "page.html", StringComparison.Ordinal);

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());

        return string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
    }

    private const string DictionaryText = "the product information and the description of every item, again and again, the product information";
    private const string PageText = "the product information and the description of every item, again and again, the product information 7";

    [TestMethod]
    public async Task StartServer_CompressionDictionaryInArguments_GetExchangesShowsUseAsDictionaryOnTheDictionary()
    {
        var sent = await SentByDictionaryExchangeAsync("/dict.bin", string.Empty);

        StringAssert.Contains(sent, "Use-As-Dictionary: match=\"/page.html\", id=\"v1\"");
    }

    [TestMethod]
    public async Task StartServer_CompressionDictionaryInArguments_GetExchangesShowsADczAnswerToARequestNamingTheHash()
    {
        var hash = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(DictionaryText)));

        var sent = await SentByDictionaryExchangeAsync("/page.html", $"Accept-Encoding: dcz\r\nAvailable-Dictionary: :{hash}:\r\n");

        StringAssert.Contains(sent, "Content-Encoding: dcz");
        StringAssert.Contains(sent, "Vary: Accept-Encoding, Available-Dictionary");
    }

    // BL-2619 (ADR-0209 decision 7): --add-header travels in start_server's arguments.
    [TestMethod]
    public async Task StartServer_AddHeaderInArguments_PutsTheFieldInTheAnswerGetExchangesShows()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET /hello.txt HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            files = new { hello_txt = "x" },
            arguments = new[] { "--allow-anonymous", "--add-header", "*=Cache-Status: surl; hit" },
        }).Replace("hello_txt", "hello.txt", StringComparison.Ordinal);

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.Contains(sent, "Cache-Status: surl; hit");
    }

    // BL-2775 (ADR-0226 decision 12): --accept-ch and --vary travel in start_server's arguments.
    [TestMethod]
    public async Task StartServer_AcceptChAndVaryInArguments_GetExchangesShowsAcceptChAndTheMobileFile()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET / HTTP/1.1\r\nHost: x\r\nSec-CH-UA-Mobile: ?1\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            files = new { index_html = "desktop page", mobile_html = "mobile page" },
            arguments = new[]
            {
                "--allow-anonymous", "--accept-ch", "/=Sec-CH-UA-Mobile", "--vary", "/=Sec-CH-UA-Mobile:?1=mobile.html",
            },
        }).Replace("index_html", "index.html", StringComparison.Ordinal).Replace("mobile_html", "mobile.html", StringComparison.Ordinal);

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.Contains(sent, "Accept-CH: Sec-CH-UA-Mobile");
        StringAssert.Contains(sent, "mobile page");
    }

    // BL-2760: a gRPC-Web call to a grpc:// server started through start_server is answered with gRPC-Web frames (the built-in
    // surl.test.Echo, over HTTP/1.1), and get_exchanges shows the message frame and the 0x80 trailers frame, not grpc-status 12.
    [TestMethod]
    public async Task StartServer_GrpcWebUnaryCall_GetExchangesShowsTheMessageFrameAndTheGrpcStatusZeroTrailersFrame()
    {
        byte[] frame = [0x00, 0x00, 0x00, 0x00, 0x04, 0x0A, 0x02, 0x68, 0x69];
        var head = Encoding.ASCII.GetBytes(
            "POST /surl.test.Echo/Echo HTTP/1.1\r\nHost: x\r\nContent-Type: application/grpc-web+proto\r\n"
            + $"Content-Length: {frame.Length}\r\n\r\n");
        var connection = new FakeConnection([.. head, .. frame]);
        await using var host = new McpTestHost(
            listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection }, areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["grpc://127.0.0.1:0"], "arguments": ["--allow-anonymous"]}""", TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .SelectMany(chunk => chunk.GetProperty("encoding").GetString() == "base64"
                ? Convert.FromBase64String(chunk.GetProperty("data").GetString()!)
                : Encoding.Latin1.GetBytes(chunk.GetProperty("data").GetString()!))
            .ToArray();
        var text = Encoding.Latin1.GetString(sent);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto\r\n");
        Assert.DoesNotContain("grpc-status: 12", text);
        StringAssert.Contains(text, "\0\0\0\0\u0004\n\u0002hi");
        StringAssert.Contains(text, "\u0080\0\0\0\u0010grpc-status: 0\r\n");
    }

    // BL-2720 (ADR-0220 decision 11): --sse travels in start_server's arguments, its event file confined to the root, and
    // the stream is read back through get_exchanges and run_store_operation.
    [TestMethod]
    public async Task StartServer_SseInArguments_ServesTheEventFileAndListStreamsShowsIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "surl-mcp-root");
        var settings = new SurlMcpHostSettings { Root = root };
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "GET /events HTTP/1.1\r\nHost: x\r\nAccept: text/event-stream\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(
            settings,
            new StartServerSafetyCheck(settings, new PathConfinement(root, () => root, _ => null)),
            new FakeListenerFactory());
        host.Seams.StartFiles["events.txt"] = "id: 1\ndata: hello stream\n\n"u8.ToArray();

        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-anonymous", "--sse", "/events=events.txt"]}""",
            TestContext.CancellationToken);
        host.Seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);
        var streams = await McpTestHost.CallAsync(
            host.RunStoreOperation, """{"server_id": "s1", "store": "sse", "operation": "list_streams"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, string.Join("\n", started.TextContent));
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.Contains(sent, "text/event-stream");
        StringAssert.Contains(sent, "data: hello stream\n\n");
        Assert.IsFalse(streams.IsError, string.Join("\n", streams.TextContent));
        StringAssert.Contains(streams.StructuredContent!.Value.GetRawText(), "/events");
    }

    [TestMethod]
    public async Task StartServer_SseInArgumentsWithNoRoot_IsRefusedNamingTheOption()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--sse", "/events=events.txt"]}""",
            TestContext.CancellationToken);

        AssertRefused(result, "--sse names a local path, and this host was started with no root");
    }

    // BL-2629 (ADR-0211 decision 7): the --oauth2-* options travel in start_server's arguments.
    [TestMethod]
    public async Task StartServer_OAuth2OptionsInArguments_AnswersAClientCredentialsRequestWithAToken()
    {
        const string body = "grant_type=client_credentials";
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "POST /oauth/token HTTP/1.1\r\nHost: x\r\n"
            + $"Authorization: Basic {Convert.ToBase64String("app:s3cret"u8.ToArray())}\r\n"
            + $"Content-Type: application/x-www-form-urlencoded\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            arguments = new[]
            {
                "--oauth2-client", "app:s3cret", "--oauth2-allow-http", "--oauth2-token-path", "/oauth/token", "--oauth2-token-lifetime", "30",
            },
        });

        var started = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var reply = Encoding.ASCII.GetString(connection.WrittenToClient);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(reply, "\"access_token\":\"");
        StringAssert.Contains(reply, "\"expires_in\":30");
        Assert.DoesNotContain("s3cret", string.Concat(started.TextContent) + started.StructuredContent);
        Assert.Contains(
            "surl: warning: --oauth2-allow-http", string.Join("\n", Strings(started.StructuredContent!.Value, "log_lines")), StringComparison.Ordinal);
    }

    // BL-2691 (ADR-0216 decision 7): the MASQUE proxy starts by listen URL, with its certificate and login in arguments.
    [TestMethod]
    public async Task StartServer_AMasqueListenUrlWithASelfSignedCertificate_StartsAndListServersShowsItsBoundUrl()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["masque://127.0.0.1:0/"], "arguments": ["--self-signed", "-U", "alice:secret"]}""",
            TestContext.CancellationToken);
        var listed = await McpTestHost.CallAsync(host.ListServers, "{}", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var server = Assert.ContainsSingle(listed.StructuredContent!.Value.GetProperty("servers").EnumerateArray());
        CollectionAssert.AreEqual(
            new[] { $"masque://127.0.0.1:{FakeListenerFactory.BoundPort}/" }, Strings(server, "bound_urls"));
    }

    // BL-2714 (ADR-0219 decision 7): the WireGuard peer starts by listen URL, with its keys in arguments, and the start log names its public key.
    [TestMethod]
    public async Task StartServer_AWireGuardListenUrlWithASeededPeer_StartsAndTheLogNamesThePublicKey()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["wireguard://127.0.0.1:0/"], "arguments": ["--wireguard-seed", "1", "--wireguard-peer", "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=,10.77.0.2"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var logLines = Strings(started.StructuredContent!.Value, "log_lines");
        Assert.Contains("wireguard public key: IvSguqMp/P05ynBFGMSD4pCO7ztM3Cy3LRIFI1zP/Cs=", logLines);
    }

    // BL-2797: the MASQUE addresses travel in arguments, and StartServerSafetyCheck needs no rule for them.
    [TestMethod]
    public async Task StartServer_MasqueAddressesInArguments_StartsWithoutAnySafetyRule()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["masque://127.0.0.1:0/"], "arguments": ["--self-signed", "--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
    }

    [TestMethod]
    public async Task StartServer_AMasqueAddressThatIsLoopback_IsRefusedWithSurlsExitCode()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["masque://127.0.0.1:0/"], "arguments": ["--self-signed", "--masque-address", "127.0.0.1"]}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(2, result.StructuredContent!.Value.GetProperty("exit_code").GetInt32());
    }

    [TestMethod]
    public async Task StartServer_AMasqueProxyThatMayRelayToAnyOrigin_IsRefusedWithoutAllowNonLoopback()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["masque://127.0.0.1:0/"], "arguments": ["--self-signed", "--proxy-allow-origin", "*"]}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        StringAssert.StartsWith(Assert.ContainsSingle(result.TextContent), "refused: the proxy origin * is not loopback");
    }

    // BL-2638 (ADR-0211 decision 7): the OpenID Connect options travel in the same arguments, and run_store_operation approves a device code.
    [TestMethod]
    public async Task StartServer_OpenIdConnectOptionsInArguments_LetAnAgentApproveADeviceCodeAndGetTokens()
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());
        var started = await McpTestHost.CallAsync(
            host.StartServer,
            JsonSerializer.Serialize(new
            {
                listen_urls = new[] { "http://127.0.0.1:0" },
                arguments = new[]
                {
                    "--user", "alice:pw", "--allow-plaintext-auth", "--oauth2-public-client", "pub", "--oauth2-allow-http",
                    "--oauth2-user", "alice;name=Alice Example", "--oauth2-token-format", "jwt",
                },
            }),
            TestContext.CancellationToken);
        var deviceReply = await ServeOnceAsync(host, "POST /oauth2/device", "client_id=pub&scope=openid");
        var device = JsonDocument.Parse(deviceReply[(deviceReply.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]).RootElement;
        var approved = await McpTestHost.CallAsync(
            host.RunStoreOperation,
            JsonSerializer.Serialize(new
            {
                server_id = "s1",
                store = "oauth2",
                operation = "approve_device",
                arguments = new { user_code = device.GetProperty("user_code").GetString(), account = "alice" },
            }),
            TestContext.CancellationToken);
        var tokenReply = await ServeOnceAsync(
            host,
            "POST /oauth2/token",
            "grant_type=" + Uri.EscapeDataString("urn:ietf:params:oauth:grant-type:device_code")
            + "&client_id=pub&device_code=" + Uri.EscapeDataString(device.GetProperty("device_code").GetString()!));

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.IsFalse(approved.IsError, approved.TextContent.FirstOrDefault());
        StringAssert.StartsWith(tokenReply, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(tokenReply, "\"access_token\":\"");
        StringAssert.Contains(tokenReply, "\"id_token\":\"");
    }

    private async Task<string> ServeOnceAsync(McpTestHost host, string requestLine, string form)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            $"{requestLine} HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: {form.Length}\r\nConnection: close\r\n\r\n{form}"));
        host.Seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        return Encoding.ASCII.GetString(connection.WrittenToClient);
    }

    [TestMethod]
    public async Task StartServer_ARefusedOAuth2ClientInArguments_IsRefusedWithoutEchoingTheSecret()
    {
        await using var host = new McpTestHost();
        var secret = new string('q', 300);
        var arguments = JsonSerializer.Serialize(new
        {
            listen_urls = new[] { "http://127.0.0.1:0" },
            arguments = new[] { "--oauth2-client", "app:" + secret, "--oauth2-allow-http" },
        });

        var result = await McpTestHost.CallAsync(host.StartServer, arguments, TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.DoesNotContain(secret, string.Concat(result.TextContent) + result.StructuredContent);
    }

    // BL-2654 (ADR-0213): --webdav travels in start_server's arguments.
    [TestMethod]
    public async Task StartServer_WebDavInArguments_AnswersPropfindWithAMultiStatusListingAFilePutByPutFile()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            "PROPFIND / HTTP/1.1\r\nHost: x\r\nDepth: 1\r\nConnection: close\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());
        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-anonymous", "--webdav"]}""",
            TestContext.CancellationToken);
        var put = await McpTestHost.CallAsync(
            host.PutFile, """{"server_id": "s1", "path": "/listed.txt", "text": "x"}""", TestContext.CancellationToken);
        host.Seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.IsFalse(put.IsError, put.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 207 ");
        StringAssert.Contains(sent, "listed.txt");
    }


    /// <summary>
    /// The path the HTTP server hosts an Oblivious HTTP gateway at (<c>--ohttp-gateway</c>, ADR-0215 decision 3), such as
    /// <c>/gateway</c>: it serves its key configuration on <c>GET</c> and opens a sealed request on <c>POST</c>, answering it from this
    /// instance. <see langword="null"/>, the default, hosts none. A path <c>surl</c> would refuse refuses the start.
    /// </summary>
    public string? OhttpGatewayPath { get; set; }

    /// <summary>
    /// The Oblivious HTTP relays the HTTP server hosts (<c>--ohttp-relay</c>, ADR-0215 decision 4), one option each, at most 16: a sealed
    /// request posted at a relay's path is forwarded to its gateway and the answer returned. A relay reaches loopback only, as the
    /// origin connector's allowed-origin rule allows, unless <c>--proxy-allow-origin</c> in <see cref="AdditionalArguments"/> widens it.
    /// None by default. May not hold null.
    /// </summary>
    public IList<SurlObliviousRelay> OhttpRelays { get; } = [];

    /// <summary>
    /// The gateway's X25519 private key as 64 hexadecimal digits (<c>--ohttp-key</c>), held in memory: Surl.Api writes no file and the
    /// key is never written to <see cref="Log"/>, an event or any exception text. <see langword="null"/>, the default, makes a key at
    /// start, or from <see cref="OhttpSeed"/> when that is given. Needs <see cref="OhttpGatewayPath"/>; an empty value is an
    /// <see cref="ArgumentException"/>, a key <c>surl</c> would refuse refuses the start naming only the in-memory file.
    /// </summary>
    public string? OhttpKey { get; set; }

    /// <summary>
    /// Makes the gateway key (unless <see cref="OhttpKey"/> gives it) and every response nonce repeatable (<c>--ohttp-seed</c>, ADR-0215
    /// decision 8), from 0 to 2^63-1; a value <c>surl</c> would refuse refuses the start. A seeded key is guessable, so this is a security
    /// loosening and warns on <see cref="Log"/>. Needs <see cref="OhttpGatewayPath"/>.
    /// </summary>
    public long? OhttpSeed { get; set; }

    /// <summary>
    /// Whether every relay to an <c>https</c> gateway trusts any certificate (<c>--ohttp-relay-insecure</c>); a security loosening that
    /// warns on <see cref="Log"/>. <see langword="false"/>, the default, checks the certificate. Needs an <see cref="OhttpRelays"/> entry
    /// with an <c>https</c> gateway URL.
    /// </summary>
    public bool OhttpRelayInsecure { get; set; }
    // BL-2727 (ADR-0221): --resumable-uploads and a --fault with after-received-bytes travel in start_server's arguments; get_exchanges
    // shows the creation, the dropped PATCH, the HEAD and the resumed PATCH.
    [TestMethod]
    public async Task StartServer_ResumableUploadsInArguments_ShowsTheCreationTheDroppedPatchAndTheResumedPatchInGetExchanges()
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());
        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-anonymous", "--allow-uploads", "--resumable-uploads", "--fault", "drop;after-received-bytes=4;command=PATCH;times=1"]}""",
            TestContext.CancellationToken);

        var created = await ServeUploadRequestAsync(host, "POST /report.bin HTTP/1.1\r\nHost: x\r\nTus-Resumable: 1.0.0\r\nUpload-Length: 10\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        var location = created.Split("\r\n").Single(line => line.StartsWith("Location:", StringComparison.OrdinalIgnoreCase))["Location:".Length..].Trim();
        var broken = await ServeUploadRequestAsync(host, PatchText(location, 0, "0123456789"));
        var head = await ServeUploadRequestAsync(host, $"HEAD {location} HTTP/1.1\r\nHost: x\r\nTus-Resumable: 1.0.0\r\nConnection: close\r\n\r\n");
        var resumed = await ServeUploadRequestAsync(host, PatchText(location, 4, "456789"));
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        StringAssert.StartsWith(created, "HTTP/1.1 201 ");
        Assert.AreEqual(string.Empty, broken);
        StringAssert.Contains(head, "Upload-Offset: 4");
        StringAssert.StartsWith(resumed, "HTTP/1.1 204 ");
        StringAssert.Contains(resumed, "Upload-Offset: 10");
        var received = exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray()
            .Select(exchange => string.Concat(exchange.GetProperty("chunks").EnumerateArray()
                .Where(chunk => chunk.GetProperty("direction").GetString() == "received")
                .Select(chunk => chunk.GetProperty("data").GetString())).Split(' ')[0])
            .ToArray();
        CollectionAssert.AreEqual(new[] { "POST", "PATCH", "HEAD", "PATCH" }, received);
    }

    private static string PatchText(string location, int offset, string body) =>
        $"PATCH {location} HTTP/1.1\r\nHost: x\r\nTus-Resumable: 1.0.0\r\nContent-Type: application/offset+octet-stream\r\nUpload-Offset: {offset}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";

    private async Task<string> ServeUploadRequestAsync(McpTestHost host, string requestText)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(requestText));
        host.Seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        return Encoding.ASCII.GetString(connection.WrittenToClient);
    }

    // BL-2647 (ADR-0212): --otlp-receiver travels in start_server's arguments; run_store_operation reads the posted span.
    [TestMethod]
    public async Task StartServer_OtlpReceiverInArguments_AnswersAnExportAndRunStoreOperationReadsTheSpan()
    {
        const string body = "{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{\"traceId\":\"5b8efff798038103d269b633813fc60c\","
            + "\"spanId\":\"eee19b7ec3c1b174\",\"name\":\"GET /thing\",\"startTimeUnixNano\":\"1\",\"endTimeUnixNano\":\"2\"}]}]}]}";
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            $"POST /v1/traces HTTP/1.1\r\nHost: x\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());
        var started = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-anonymous", "--otlp-receiver"]}""",
            TestContext.CancellationToken);
        host.Seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", TestContext.CancellationToken);
        var spans = await McpTestHost.CallAsync(
            host.RunStoreOperation,
            """{"server_id": "s1", "store": "otlp", "operation": "read_spans", "arguments": {"name": "GET /thing"}}""",
            TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        var sent = string.Concat(exchange.GetProperty("chunks").EnumerateArray()
            .Where(chunk => chunk.GetProperty("direction").GetString() == "sent")
            .Select(chunk => chunk.GetProperty("data").GetString()));
        StringAssert.StartsWith(sent, "HTTP/1.1 200 ");
        Assert.IsFalse(spans.IsError, spans.TextContent.FirstOrDefault());
        StringAssert.Contains(string.Concat(spans.TextContent) + spans.StructuredContent, "5b8efff798038103d269b633813fc60c");
    }

    [TestMethod]
    public void Description_NamesTheFourMiBMessageLimitAndPointsAtPutFile()
    {
        StringAssert.Contains(StartServerTool.Description, "The whole `tools/call` message is at most 4 MiB (4194304 bytes)");
        StringAssert.Contains(StartServerTool.Description, "`put_file`");
    }

    [TestMethod]
    public void PutFileDescription_NamesTheSameLimitForOneFilesTextPlusItsJson()
    {
        StringAssert.Contains(PutFileTool.Description, "The whole `tools/call` message is at most 4 MiB (4194304 bytes)");
        StringAssert.Contains(PutFileTool.Description, "one file's text plus its JSON");
    }

    [TestMethod]
    public void SeedDescriptions_LeadWithTheFourMiBMessageLimitBeforeTheSixteenMiBStoreLimit()
    {
        string[] descriptions = [PutFileTool.Description, SeedMailTool.Description, PublishMessageTool.Description];

        foreach (var description in descriptions)
        {
            Assert.IsLessThan(description.IndexOf("16 MiB", StringComparison.Ordinal), description.IndexOf("4 MiB (4194304 bytes)", StringComparison.Ordinal), description);
        }
    }

    [TestMethod]
    public void GetEventsDescription_NamesTheChangeFilter()
    {
        StringAssert.Contains(GetEventsTool.Description, "name, change and sequence");
    }

    [TestMethod]
    public async Task Handler_HttpOnLoopbackPortZero_ReturnsTheServersIdAndBoundUrl()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
        var structured = result.StructuredContent!.Value;
        Assert.AreEqual("s1", structured.GetProperty("server_id").GetString());
        CollectionAssert.AreEqual(new[] { "http://127.0.0.1:0" }, Strings(structured, "listen_urls"));
        CollectionAssert.AreEqual(new[] { BoundHttpUrl }, Strings(structured, "bound_urls"));
        Assert.AreEqual(structured.GetRawText(), Assert.ContainsSingle(result.TextContent));
    }

    [TestMethod]
    public async Task Handler_AStartThatLogs_ReturnsTheLinesItLoggedAndCopiesThemToStandardError()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--allow-uploads"]}""", TestContext.CancellationToken);

        var logLines = Strings(result.StructuredContent!.Value, "log_lines");
        Assert.IsNotEmpty(logLines);
        foreach (var line in logLines)
        {
            StringAssert.Contains(host.ErrorOutput.ToString(), line);
        }
    }

    [TestMethod]
    public async Task Handler_TwoStarts_NumbersTheServersInOrder()
    {
        await using var host = new McpTestHost();

        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);
        var second = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["ftp://[::1]:0"]}""", TestContext.CancellationToken);

        Assert.AreEqual("s2", second.StructuredContent!.Value.GetProperty("server_id").GetString());
    }

    [TestMethod]
    public async Task Handler_HttpsWithNoCertificate_IsAnErrorNamingExitCode58AndSurlsText()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["https://127.0.0.1:0"]}""", TestContext.CancellationToken);

        AssertCertificateProblem(result);
        Assert.IsEmpty(host.Servers.List());
    }

    [TestMethod]
    public async Task Handler_ProductionStartAndHttpsWithNoCertificate_IsAnErrorNamingExitCode58BeforeAnythingBinds()
    {
        await using var servers = new RunningSurlServers(new SurlMcpHostSettings(), TextWriter.Null, TimeProvider.System);
        var tool = StartServerTool.Create(servers);

        var result = await McpTestHost.CallAsync(tool, """{"listen_urls": ["https://127.0.0.1:0"]}""", TestContext.CancellationToken);

        AssertCertificateProblem(result);
    }

    [TestMethod]
    public async Task Handler_AnUnknownScheme_IsAnErrorNamingSurlsExitCode()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["nosuch://127.0.0.1:0"]}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(1, result.StructuredContent!.Value.GetProperty("exit_code").GetInt32());
        Assert.AreEqual("UnsupportedProtocol", result.StructuredContent!.Value.GetProperty("exit_code_name").GetString());
    }

    [TestMethod]
    public async Task Handler_McpStdioListenUrl_IsAnErrorNamingExitCode2()
    {
        await using var host = new McpTestHost(areExtensionsTurnedOn: true);

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["mcp+stdio:"]}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(2, result.StructuredContent!.Value.GetProperty("exit_code").GetInt32());
        Assert.AreEqual("FailedInit", result.StructuredContent!.Value.GetProperty("exit_code_name").GetString());
        StringAssert.StartsWith(Assert.ContainsSingle(result.TextContent), "surl: mcp+stdio:");
        var listed = await McpTestHost.CallAsync(host.ListServers, "{}", TestContext.CancellationToken);
        Assert.AreEqual(0, listed.StructuredContent!.Value.GetProperty("servers").GetArrayLength());
    }

    [TestMethod]
    public async Task Handler_AnOptionAHostOwns_IsAnErrorWithSurlApisMessageAndNoExitCode()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--version"]}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.StructuredContent);
        StringAssert.Contains(Assert.ContainsSingle(result.TextContent), "--version");
    }

    [TestMethod]
    [DataRow("0.0.0.0")]
    [DataRow("192.168.1.10")]
    [DataRow("example.com")]
    public async Task Handler_ANonLoopbackHost_IsRefused(string listenHost)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, $$"""{"listen_urls": ["http://{{listenHost}}:0"]}""", TestContext.CancellationToken);

        AssertRefused(result, $"the listen host {listenHost} is not loopback");
        Assert.IsEmpty(host.Servers.List());
    }

    [TestMethod]
    public async Task Handler_ANonLoopbackHostAsAPositionalArgument_IsRefused()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["ftp://0.0.0.0:0"]}""",
            TestContext.CancellationToken);

        AssertRefused(result, "the listen host 0.0.0.0 is not loopback");
    }

    [TestMethod]
    public async Task Handler_ANonLoopbackHostOnAHostThatAllowsIt_Starts()
    {
        await using var host = new McpTestHost(new SurlMcpHostSettings { AllowNonLoopback = true });

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://0.0.0.0:0"]}""", TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
    }

    [TestMethod]
    public async Task Handler_ABastionWithTcpForwarding_StartsAndTheStartLogShowsTheWarning()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["sftp://127.0.0.1:0"], "arguments": ["--throwaway-hostkey", "--allow-tcp-forwarding"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
        Assert.Contains(
            "surl: warning: --allow-tcp-forwarding: a logged-in SSH client may open TCP connections to loopback",
            Strings(result.StructuredContent!.Value, "log_lines"));
    }

    [TestMethod]
    public async Task Handler_ABastionForwardingToANonLoopbackDestination_IsRefusedWithoutAllowNonLoopback()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["sftp://127.0.0.1:0"], "arguments": ["--throwaway-hostkey", "--allow-tcp-forwarding", "--tcp-forwarding-destination", "*"]}""",
            TestContext.CancellationToken);

        AssertRefused(result, "the forwarding destination * is not loopback");
    }

    [TestMethod]
    public async Task Handler_OneServerPastTheLimit_IsRefusedNamingTheLimit()
    {
        await using var host = new McpTestHost(new SurlMcpHostSettings { MaxServers = 2 });
        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);
        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        AssertRefused(result, "at most 2 servers run at once");
        Assert.HasCount(2, host.Servers.List());
    }

    [TestMethod]
    public async Task Handler_APathOptionOnAHostWithNoRoot_IsRefused()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--directory", "served"]}""",
            TestContext.CancellationToken);

        AssertRefused(result, "--directory names a local path, and this host was started with no root");
    }

    [TestMethod]
    public async Task Handler_APathOutsideTheRoot_IsRefusedNamingTheOption()
    {
        var root = Path.Combine(Path.GetTempPath(), "surl-mcp-root");
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere", "user.txt");
        await using var host = new McpTestHost(
            new SurlMcpHostSettings { Root = root },
            new StartServerSafetyCheck(new SurlMcpHostSettings { Root = root }, new PathConfinement(root, () => root, _ => null)));

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            $$"""{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--user-file", {{JsonSerializer.Serialize(outside)}}]}""",
            TestContext.CancellationToken);

        AssertRefused(result, $"--user-file names {outside}, which is not inside the root");
    }

    [TestMethod]
    public async Task Handler_ADataDirectoryInsideTheRoot_Starts()
    {
        var root = Path.Combine(Path.GetTempPath(), "surl-mcp-root");
        var settings = new SurlMcpHostSettings { Root = root };
        await using var host = new McpTestHost(settings, new StartServerSafetyCheck(settings, new PathConfinement(root, () => root, _ => null)));

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["--directory", "served"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError, string.Join("\n", result.TextContent));
    }

    [TestMethod]
    [DataRow("-K")]
    [DataRow("--config")]
    public async Task Handler_AConfigFile_IsRefused(string option)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            $$"""{"listen_urls": ["http://127.0.0.1:0"], "arguments": ["{{option}}", "surl.conf"]}""",
            TestContext.CancellationToken);

        AssertRefused(result, StartServerSafetyCheck.ConfigFileRule);
    }

    [TestMethod]
    [DataRow("""["-sKsurl.conf"]""")]
    [DataRow("""["-sK", "surl.conf"]""")]
    [DataRow("""["-vKsurl.conf"]""")]
    [DataRow("""["-vK", "surl.conf"]""")]
    public async Task Handler_AConfigFileInAShortBundle_IsRefusedBeforeSurlApiCouldReadIt(string words)
    {
        var starts = 0;
        await using var servers = new RunningSurlServers(
            new SurlMcpHostSettings(),
            TextWriter.Null,
            TimeProvider.System,
            (_, _) =>
            {
                starts++;
                throw new InvalidOperationException("Surl.Api, which reads config files, must not be reached.");
            });

        var result = await McpTestHost.CallAsync(
            StartServerTool.Create(servers),
            $$"""{"listen_urls": ["http://127.0.0.1:0"], "arguments": {{words}}}""",
            TestContext.CancellationToken);

        AssertRefused(result, StartServerSafetyCheck.ConfigFileRule);
        Assert.AreEqual(0, starts);
        Assert.IsEmpty(servers.List());
    }

    [TestMethod]
    [DataRow("""["--log-file", "x.log"]""", "--log-file")]
    [DataRow("""["--trace", "t"]""", "--trace")]
    [DataRow("""["--trace-ascii=t"]""", "--trace-ascii")]
    [DataRow("""["--log-file=x.log"]""", "--log-file")]
    public async Task Handler_AHostOwnedFileOption_IsRefusedInSurlMcpsTermsAndStartsNothing(string words, string option)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            $$"""{"listen_urls": ["http://127.0.0.1:0"], "arguments": {{words}}}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        var text = string.Join("\n", result.TextContent);
        StringAssert.Contains(text, option);
        StringAssert.Contains(text, "standard error");
        StringAssert.Contains(text, "get_exchanges");
        StringAssert.Contains(text, "get_events");
        Assert.DoesNotContain("SurlServerOptions", text);
        Assert.IsEmpty(host.Servers.List());
    }

    [TestMethod]
    public async Task Handler_FilesAndBase64Files_ServesBoth()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "files": {"index.html": "<p>hi</p>"}, "files_base64": {"data.bin": "AAEC"}}""",
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError, string.Join("\n", result.TextContent));
    }

    [TestMethod]
    [DataRow("""{"listen_urls": ["http://127.0.0.1:0"], "files": {"a.txt": 1}}""", "files.a.txt: expected a string")]
    [DataRow("""{"listen_urls": ["http://127.0.0.1:0"], "files_base64": {"a.bin": "not base64!"}}""", "files_base64.a.bin: expected a base64 string")]
    [DataRow("""{"listen_urls": ["http://127.0.0.1:0"], "files": {"a.txt": "x"}, "files_base64": {"a.txt": "AA=="}}""",
        "files_base64.a.txt: the path is given more than once across files and files_base64")]
    public async Task Handler_FilesThatCannotBeServed_IsAnErrorNamingThePath(string argumentsJson, string expected)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(host.StartServer, argumentsJson, TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(expected, Assert.ContainsSingle(result.TextContent));
    }

    [TestMethod]
    public async Task Handler_ABadFilePath_IsAnErrorWithSurlApisMessage()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"], "files": {"../a.txt": "x"}}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.StructuredContent);
    }

    [TestMethod]
    public void InputSchema_ListsCookiesAsAtMost64Strings()
    {
        using var schema = JsonDocument.Parse(StartServerTool.InputSchema);

        var cookies = schema.RootElement.GetProperty("properties").GetProperty("cookies");

        Assert.AreEqual("array", cookies.GetProperty("type").GetString());
        Assert.AreEqual("string", cookies.GetProperty("items").GetProperty("type").GetString());
        Assert.AreEqual(64, cookies.GetProperty("maxItems").GetInt32());
        StringAssert.Contains(cookies.GetProperty("description").GetString(), "--set-cookie");
    }

    [TestMethod]
    public async Task Handler_Cookies_SetsEachOnTheServersReplyInOrder()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            $"GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\nUser-Agent: curl/8.21.0\r\nAccept: */*\r\n\r\n"));
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection });

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """
            {"listen_urls": ["http://127.0.0.1:0"], "files": {"hello.txt": "hello"},
             "cookies": ["session=t1;Path=/;HttpOnly", "theme=dark"]}
            """,
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError, string.Join("\n", result.TextContent));
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var reply = Encoding.ASCII.GetString(connection.WrittenToClient);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(reply, "\r\nSet-Cookie: session=t1; Path=/; HttpOnly\r\nSet-Cookie: theme=dark\r\n");
    }

    [TestMethod]
    public async Task Handler_ABadCookie_IsAnErrorWithSurlsSetCookieTextAndStartsNothing()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://127.0.0.1:0"], "cookies": ["noequals"]}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        var structured = result.StructuredContent!.Value;
        Assert.AreEqual(2, structured.GetProperty("exit_code").GetInt32());
        Assert.AreEqual("FailedInit", structured.GetProperty("exit_code_name").GetString());
        StringAssert.StartsWith(
            Assert.ContainsSingle(result.TextContent), "surl: option --set-cookie: the cookie needs a name=value pair");
        Assert.IsEmpty(host.Servers.List());
    }

    // An option in listen_urls would take the --set-cookie that Surl.Api composes after it as its value, leaving
    // the cookie as a word the safety check never read.
    [TestMethod]
    [DataRow("""["--directory=/outside-any-root"]""", "[]")]
    [DataRow("""["--config=surl.conf"]""", "[]")]
    [DataRow("""["http://0.0.0.0:0"]""", """["--max-time", "5", "--directory=."]""")]
    public async Task Handler_AnOptionAmongListenUrlsBeforeACookie_IsRefusedAndStartsNothing(string cookies, string words)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            $$"""{"listen_urls": ["http://127.0.0.1:0", "--directory"], "cookies": {{cookies}}, "arguments": {{words}}}""",
            TestContext.CancellationToken);

        AssertRefused(result, "listen_urls holds --directory, which is an option; put options in arguments");
        Assert.IsEmpty(host.Servers.List());
    }

    [TestMethod]
    public async Task Create_HostSettings_StartsServersAtTheHostsLogLevel()
    {
        await using var host = new McpTestHost(new SurlMcpHostSettings { LogLevel = LogLevel.None });

        var result = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        Assert.IsEmpty(Strings(result.StructuredContent!.Value, "log_lines"));
    }

    [TestMethod]
    public void Create_NullServers_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => StartServerTool.Create(null!));

    // BL-2755: a TLSA line (RFC 6698 section 2.2) in dns_zones is held and listed back in presentation form.
    [TestMethod]
    public async Task Handler_DnsZoneWithATlsaLine_IsListedBackWithTheTlsaRecordInPresentationForm()
    {
        const string digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        var zoneText = "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\n"
            + $"_443._tcp.www IN TLSA 3 1 1 {digest}\n";
        await using var host = new McpTestHost(null, areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer,
            JsonSerializer.Serialize(new
            {
                listen_urls = new[] { "dns://127.0.0.1:0" },
                arguments = new[] { "--allow-anonymous" },
                dns_zones = new[] { new { apex = "example.com", zone_text = zoneText } },
            }),
            TestContext.CancellationToken);
        var zone = await McpTestHost.CallAsync(host.ReadZone, """{"server_id": "s1", "apex": "example.com"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.IsFalse(zone.IsError, zone.TextContent.FirstOrDefault());
        StringAssert.Contains(zone.StructuredContent!.Value.GetProperty("zone").GetString()!, $"TLSA 3 1 1 {digest}");
    }

    private static string[] Strings(JsonElement structured, string name) =>
        [.. structured.GetProperty(name).EnumerateArray().Select(item => item.GetString()!)];

    private static void AssertCertificateProblem(McpToolResult result)
    {
        Assert.IsTrue(result.IsError);
        var structured = result.StructuredContent!.Value;
        Assert.AreEqual(58, structured.GetProperty("exit_code").GetInt32());
        Assert.AreEqual("CertificateProblem", structured.GetProperty("exit_code_name").GetString());
        const string Line = "(58) https://127.0.0.1:0/ needs a certificate: give --cert <file>, or --self-signed for a throwaway one";
        CollectionAssert.AreEqual(new[] { Line }, Strings(structured, "lines"));
        Assert.AreEqual("surl: " + Line, Assert.ContainsSingle(result.TextContent));
    }

    private static void AssertRefused(McpToolResult result, string ruleStart)
    {
        Assert.IsTrue(result.IsError);
        var rule = result.StructuredContent!.Value.GetProperty("refused").GetString()!;
        Assert.StartsWith(ruleStart, rule);
        Assert.AreEqual("refused: " + rule, Assert.ContainsSingle(result.TextContent));
    }

    // BL-2840 (ADR-0217 decision 10): --named-pipe travels in arguments and the result names the pipe.
    [TestMethod]
    public async Task StartServer_NamedPipeInArguments_ReportsThePipeAndKeepsTheListenUrlAsTheBoundUrl()
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://localhost/"], "arguments": ["--named-pipe", "surl-test"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError, result.TextContent.FirstOrDefault());
        var structured = result.StructuredContent!.Value;
        Assert.AreEqual(@"\\.\pipe\surl-test", structured.GetProperty("named_pipe").GetString());
        Assert.AreEqual(result.StructuredContent!.Value.GetRawText(), Assert.ContainsSingle(result.TextContent));
    }

    [TestMethod]
    public async Task StartServer_NoNamedPipe_LeavesNamedPipeOut()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        Assert.IsFalse(result.StructuredContent!.Value.TryGetProperty("named_pipe", out _));
    }

    [TestMethod]
    public async Task StartServer_AFixedNamedPipeOutsideThePrefix_IsRefusedWithoutAllowNonLoopback()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://localhost/"], "arguments": ["--named-pipe", "docker_engine"]}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        StringAssert.StartsWith(Assert.ContainsSingle(result.TextContent), "refused: the pipe name docker_engine is not * or under surl-");
    }

    // BL-2847 (ADR-0218 decisions 7 and 8): --vm-socket travels in arguments and the result names the endpoint.
    [TestMethod]
    public async Task StartServer_LocalVsockInArguments_ReportsTheEndpointAndKeepsTheListenUrlAsTheBoundUrl()
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory());

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            """{"listen_urls": ["http://localhost/"], "arguments": ["--vm-socket", "vsock:local:5000"]}""",
            TestContext.CancellationToken);

        Assert.IsFalse(result.IsError, result.TextContent.FirstOrDefault());
        Assert.AreEqual("vsock:local:5000", result.StructuredContent!.Value.GetProperty("vm_socket").GetString());
    }

    [TestMethod]
    public async Task StartServer_NoVmSocket_LeavesVmSocketOut()
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        Assert.IsFalse(result.StructuredContent!.Value.TryGetProperty("vm_socket", out _));
    }

    [TestMethod]
    [DataRow("vsock:host:5000")]
    [DataRow("vsock:any:5000")]
    [DataRow("hyperv:children:2761")]
    public async Task StartServer_AVmSocketReachingAnotherPartition_IsRefusedWithoutAllowNonLoopback(string endpoint)
    {
        await using var host = new McpTestHost();

        var result = await McpTestHost.CallAsync(
            host.StartServer,
            $$"""{"listen_urls": ["http://localhost/"], "arguments": ["--vm-socket", "{{endpoint}}"]}""",
            TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        StringAssert.StartsWith(Assert.ContainsSingle(result.TextContent), "refused: the VM socket " + endpoint[..endpoint.LastIndexOf(':')]);
    }

    [TestMethod]
    public void Description_NamesTheVmSocketOptionAndTheVmSocketResult()
    {
        StringAssert.Contains(StartServerTool.Description, "`--vm-socket`");
        StringAssert.Contains(StartServerTool.Description, "`vm_socket`");
    }

    [TestMethod]
    public void Description_NamesTheNamedPipeOptionAndTheNamedPipeResult()
    {
        StringAssert.Contains(StartServerTool.Description, "`--named-pipe`");
        StringAssert.Contains(StartServerTool.Description, "`named_pipe`");
    }
}
