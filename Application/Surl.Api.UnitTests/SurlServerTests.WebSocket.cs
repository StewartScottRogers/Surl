using System.Text;

namespace Surl.Api;

// BL-2769 (ADR-0225 decision 6): SurlServerOptions.WebSocketSubprotocols and WebSocketEcho reach the WebSocket server through the fake listener.
public sealed partial class SurlServerTests
{
    private static byte[] WebSocketClientBytes(string? offered, params string[] textMessages)
    {
        var head = "GET / HTTP/1.1\r\nHost: 127.0.0.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
            + "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n"
            + (offered is null ? string.Empty : $"Sec-WebSocket-Protocol: {offered}\r\n") + "\r\n";
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(head));
        foreach (var message in textMessages)
        {
            var payload = Encoding.UTF8.GetBytes(message);
            byte[] mask = [1, 2, 3, 4];
            bytes.AddRange([0x81, (byte)(0x80 | payload.Length), .. mask]);
            bytes.AddRange(payload.Select((value, index) => (byte)(value ^ mask[index % 4])));
        }

        return [.. bytes];
    }

    [TestMethod]
    public async Task WebSocketSubprotocols_GraphqlTransportWs_AcknowledgesTheInitAndAnswersASubscribeWithNext()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("ws://127.0.0.1:0");
        options.AllowAnonymous = true;
        // Never advanced, so the connection_init wait cannot run out however slow the machine is (BL-2953).
        options.TimeProvider = new ManualTimeProvider();
        options.WebSocketSubprotocols.Add("graphql-transport-ws");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await server.Messages.PublishAsync("graphql", """{"data":{"hello":"world"}}"""u8.ToArray(), retain: true, TestContext.CancellationToken);

        var reply = Encoding.UTF8.GetString(await ServeBytesAsync(
            seams,
            "ws",
            WebSocketClientBytes(
                "graphql-transport-ws",
                """{"type":"connection_init"}""",
                """{"id":"1","type":"subscribe","payload":{"query":"{ hello }"}}""")));

        StringAssert.StartsWith(reply, "HTTP/1.1 101 Switching Protocols\r\n");
        StringAssert.Contains(reply, "Sec-WebSocket-Protocol: graphql-transport-ws\r\n");
        StringAssert.Contains(reply, "connection_ack");
        StringAssert.Contains(reply, "\"type\":\"next\"");
    }

    [TestMethod]
    public async Task WebSocketEcho_AClientMessage_IsEchoedBack()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("ws://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.WebSocketEcho = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = Encoding.UTF8.GetString(await ServeBytesAsync(seams, "ws", WebSocketClientBytes(null, "echo-me")));

        StringAssert.StartsWith(reply, "HTTP/1.1 101 Switching Protocols\r\n");
        StringAssert.Contains(reply, "echo-me");
    }

    [TestMethod]
    public async Task RequireWebSocketSubprotocol_AnOfferNamingNoneServed_IsRefusedWith400()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("ws://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.WebSocketSubprotocols.Add("v12.stomp");
        options.RequireWebSocketSubprotocol = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = Encoding.UTF8.GetString(await ServeBytesAsync(seams, "ws", WebSocketClientBytes("chat")));

        StringAssert.StartsWith(reply, "HTTP/1.1 400 ");
    }
}
