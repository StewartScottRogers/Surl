using System.Text;
using Surl.Cli;
using Surl.MessageBus;

namespace Surl.Composition;

/// <summary>
/// <c>--ws-subprotocol</c> and <c>--ws-subprotocol-required</c> as <c>surl</c> composes them (ADR-0225 decision 3, BL-2768): the
/// WebSocket server speaks the chosen subprotocols over the instance's one message bus. Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static byte[] WebSocketUpgrade(string? offered, params string[] clientTextMessages)
    {
        var head = "GET / HTTP/1.1\r\nHost: 127.0.0.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
            + "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n"
            + (offered is null ? string.Empty : $"Sec-WebSocket-Protocol: {offered}\r\n") + "\r\n";
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(head));
        foreach (var message in clientTextMessages)
        {
            var payload = Encoding.UTF8.GetBytes(message);
            byte[] mask = [1, 2, 3, 4];
            bytes.AddRange([0x81, (byte)(0x80 | payload.Length), .. mask]);
            bytes.AddRange(payload.Select((value, index) => (byte)(value ^ mask[index % 4])));
        }

        return [.. bytes];
    }

    private async Task<string> WebSocketReplyAsync(byte[] request, params string[] options)
    {
        var connection = new FakeConnection(request);
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["ws"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "ws://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    [TestMethod]
    [DataRow("graphql-transport-ws")]
    [DataRow("wamp.2.json")]
    [DataRow("v12.stomp")]
    public async Task ComposeAsync_WsWithASubprotocol_NamesItInTheUpgrade(string name)
    {
        var reply = await WebSocketReplyAsync(WebSocketUpgrade(name), "--ws-subprotocol", name);

        StringAssert.StartsWith(reply, "HTTP/1.1 101 Switching Protocols\r\n");
        StringAssert.Contains(reply, $"Sec-WebSocket-Protocol: {name}\r\n");
    }

    [TestMethod]
    public async Task ComposeAsync_WsWithStomp_AnswersConnectWithConnected()
    {
        var reply = await WebSocketReplyAsync(
            WebSocketUpgrade("v12.stomp", "CONNECT\naccept-version:1.2\nhost:x\n\n\0"), "--ws-subprotocol", "v12.stomp");

        StringAssert.Contains(reply, "CONNECTED");
        StringAssert.Contains(reply, "version:1.2");
    }

    [TestMethod]
    public async Task ComposeAsync_WsWithNoSubprotocolOption_NamesNoneEvenWhenOffered()
    {
        var reply = await WebSocketReplyAsync(WebSocketUpgrade("v12.stomp"), "--ws-echo");

        StringAssert.StartsWith(reply, "HTTP/1.1 101 Switching Protocols\r\n");
        Assert.DoesNotContain("Sec-WebSocket-Protocol", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_WsSubprotocolRequiredAndAnOfferNamingNoneServed_RefusesTheUpgrade()
    {
        var reply = await WebSocketReplyAsync(
            WebSocketUpgrade("chat"), "--ws-subprotocol", "v12.stomp", "--ws-subprotocol-required");

        StringAssert.StartsWith(reply, "HTTP/1.1 400 ");
        Assert.DoesNotContain("101 Switching", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_WsStompSubscriber_ReceivesAMessagePublishedOnTheSharedBus()
    {
        var connection = new FakeConnection(
            WebSocketUpgrade(
                "v12.stomp",
                "CONNECT\naccept-version:1.2\nhost:x\n\n\0",
                "SUBSCRIBE\nid:0\ndestination:/topic/orders\nreceipt:r1\n\n\0"),
            holdsOpen: true);
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["ws"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--ws-subprotocol", "v12.stomp", "--allow-anonymous", "ws://127.0.0.1:0/"), seams.Seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await WaitForWrittenAsync(connection, "RECEIPT");
        await serving.Stores.SeedPublishAsync(new BusMessage("orders", Encoding.UTF8.GetBytes("from-another-protocol")), TestContext.CancellationToken);
        await WaitForWrittenAsync(connection, "from-another-protocol");
        await stop.CancelAsync();
        await serve;

        StringAssert.Contains(Encoding.UTF8.GetString(connection.WrittenBytes), "destination:/topic/orders");
    }

    [TestMethod]
    public async Task ComposeAsync_WsStompSubscriberToAQueue_ReceivesAMessageAStompClientSent()
    {
        var subscriber = new FakeConnection(
            WebSocketUpgrade(
                "v12.stomp",
                "CONNECT\naccept-version:1.2\nhost:x\n\n\0",
                "SUBSCRIBE\nid:0\ndestination:/queue/jobs\nreceipt:r1\n\n\0"),
            holdsOpen: true);
        var sender = new FakeConnection(
            Encoding.ASCII.GetBytes("CONNECT\naccept-version:1.2\nhost:x\n\n\0SEND\ndestination:/queue/jobs\n\nfrom-stomp-server\0DISCONNECT\n\n\0"));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>>
            {
                ["ws"] = Task.FromResult(subscriber),
                ["stomp"] = Task.FromResult(sender),
            },
        });
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--ws-subprotocol", "v12.stomp", "--allow-anonymous", "ws://127.0.0.1:0/", "stomp://127.0.0.1:0/"], ["stomp"]).CommandLine!,
            seams.Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await WaitForWrittenAsync(subscriber, "from-stomp-server");
        await stop.CancelAsync();
        await serve;

        StringAssert.Contains(Encoding.UTF8.GetString(subscriber.WrittenBytes), "destination:/queue/jobs");
    }

    private async Task WaitForWrittenAsync(FakeConnection connection, string text)
    {
        while (!Encoding.UTF8.GetString(connection.WrittenBytes).Contains(text, StringComparison.Ordinal))
        {
            await Task.Delay(5, TestContext.CancellationToken);
        }
    }

    [TestMethod]
    public void WebSocketSubprotocolComposition_RegistersExactlyTheThreeNamesTheOptionAccepts()
    {
        CollectionAssert.AreEquivalent(
            new[] { "graphql-transport-ws", "wamp.2.json", "v12.stomp" }, WebSocketSubprotocolComposition.Registrations.Keys.ToArray());
    }
}
