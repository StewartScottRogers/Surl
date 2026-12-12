using System.Text.Json;
using System.Threading.Channels;
using Surl.Api;
using Surl.Http3;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// An HTTP/3 fetch through the MASQUE proxy to Surl's own HTTP/3 server, both started with <c>start_server</c> (BL-2801,
/// ADR-0216). The proxy's client side is in memory (a fake datagram flow, BL-2894); the HTTP/3 server is on a real loopback
/// socket, because the proxy's UDP flow to its origin is a real one. A second QUIC connection nested in the CONNECT-UDP tunnel
/// (RFC 9298) runs the GET, and the agent's tools show what happened.
/// </summary>
[TestClass]
public sealed class MasqueProxyMcpTests
{
    private const string StartHttp3Server =
        """{"listen_urls": ["https://127.0.0.1:0"], "arguments": ["--self-signed", "--http3"], "files": {"hello.txt": "hello"}}""";

    private const string StartProxy =
        """{"listen_urls": ["masque://127.0.0.1:0/"], "arguments": ["--self-signed"]}""";

    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task StartServer_AnH3GetNestedInAConnectUdpTunnel_IsAnsweredAndTheToolsShowTheTunnelAndTheExchange()
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeLimit);
        using var client = new Http3MasqueTunnelClient();
        await using var host = new StartedThroughTools(client);
        var origin = await host.StartAsync(StartHttp3Server, patience.Token);
        var proxy = await host.StartAsync(StartProxy, patience.Token);
        var originPort = new Uri(origin.GetProperty("bound_urls")[0].GetString()!).Port;

        await client.OpenOuterAsync(patience.Token);
        var connect = await client.ConnectUdpAsync("127.0.0.1", originPort, patience.Token);
        await client.OpenInnerAsync(patience.Token);
        client.Inner.Send(0, client.Inner.Request("GET", "/hello.txt"), fin: true);
        await client.PumpUntilAsync(() => client.Inner.HasEnded(0), patience.Token);
        var response = client.Inner.Response(0);
        var opened = await host.WaitForMasqueEventAsync("s2", 0, patience.Token);
        client.Outer.Reset(0);
        var closed = await host.WaitForMasqueEventAsync("s2", opened.GetProperty("sequence").GetInt64(), patience.Token);
        var exchanges = await McpTestHost.CallAsync(host.GetExchanges, """{"server_id": "s1"}""", patience.Token);
        var events = await McpTestHost.CallAsync(host.GetEvents, """{"server_id": "s2", "kinds": ["masque_tunnel"]}""", patience.Token);

        Assert.IsFalse(string.IsNullOrEmpty(proxy.GetProperty("server_id").GetString()));
        Assert.AreEqual("200", connect.Status);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("hello", response.BodyText);
        Assert.IsTrue(response.Fin);
        Assert.AreEqual("connect-udp", opened.GetProperty("tunnel_kind").GetString());
        Assert.AreEqual($"127.0.0.1:{originPort}", opened.GetProperty("target").GetString());
        Assert.AreEqual("opened", opened.GetProperty("state").GetString());
        Assert.AreEqual("closed", closed.GetProperty("state").GetString());
        CollectionAssert.AreEqual(
            new[] { "opened", "closed" },
            events.StructuredContent!.Value.GetProperty("events").EnumerateArray().Select(item => item.GetProperty("state").GetString()).ToArray());
        var exchange = Assert.ContainsSingle(exchanges.StructuredContent!.Value.GetProperty("exchanges").EnumerateArray());
        Assert.AreEqual("https", exchange.GetProperty("scheme").GetString());
        Assert.AreEqual(originPort, new Uri(exchange.GetProperty("listen_url").GetString()!).Port);
    }

    [TestMethod]
    public async Task StartServer_ConnectUdpToATargetOutsideLoopback_IsRefusedWith403AndProxyStatusAndTheToolsShowTheRefusal()
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeLimit);
        using var client = new Http3MasqueTunnelClient();
        await using var host = new StartedThroughTools(client);
        await host.StartAsync(StartProxy, patience.Token);

        await client.OpenOuterAsync(patience.Token);
        var refusal = await client.ConnectUdpAsync("192.0.2.1", 53, patience.Token);
        var refused = await host.WaitForMasqueEventAsync("s1", 0, patience.Token);

        Assert.AreEqual("403", refusal.Status);
        CollectionAssert.Contains(refusal.RegularFields, "proxy-status: surl; error=destination_ip_prohibited");
        Assert.AreEqual("refused", refused.GetProperty("state").GetString());
        Assert.AreEqual("192.0.2.1:53", refused.GetProperty("target").GetString());
    }

    /// <summary>
    /// The tools over servers that start through the fake listener factory when they are the MASQUE proxy, which serves
    /// <see cref="Http3MasqueTunnelClient.Outer"/>'s flow, and through sockets otherwise.
    /// </summary>
    private sealed class StartedThroughTools : IAsyncDisposable
    {
        private readonly RunningSurlServers servers;

        public StartedThroughTools(Http3MasqueTunnelClient client)
        {
            var flows = Channel.CreateUnbounded<IDatagramFlow>();
            flows.Writer.TryWrite(client.Outer.Flow);
            var fakeSeams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = flows }).Host;
            var socketSeams = new ApiTestSeams().Host with { CreateListenerFactory = SurlServerHostSeams.CreateSocketListenerFactory };
            servers = new RunningSurlServers(
                new SurlMcpHostSettings(),
                new StringWriter(),
                TimeProvider.System,
                (options, token) =>
                {
                    options.AreExtensionsTurnedOn = true;
                    var isProxy = options.ListenUrls.Any(url => url.StartsWith("masque:", StringComparison.Ordinal));
                    return SurlServer.StartAsync(options, isProxy ? fakeSeams : socketSeams, token);
                });
            StartTool = StartServerTool.Create(servers);
            GetExchanges = GetExchangesTool.Create(servers);
            GetEvents = GetEventsTool.Create(servers);
            WaitForEvent = WaitForEventTool.Create(servers);
        }

        public McpTool GetExchanges { get; }

        public McpTool GetEvents { get; }

        private McpTool StartTool { get; }

        private McpTool WaitForEvent { get; }

        public async Task<JsonElement> StartAsync(string argumentsJson, CancellationToken cancellationToken)
        {
            var result = await McpTestHost.CallAsync(StartTool, argumentsJson, cancellationToken);
            Assert.IsFalse(result.IsError, result.TextContent.FirstOrDefault());
            return result.StructuredContent!.Value;
        }

        public async Task<JsonElement> WaitForMasqueEventAsync(string serverId, long afterSequence, CancellationToken cancellationToken)
        {
            var result = await McpTestHost.CallAsync(
                WaitForEvent,
                $$"""{"server_id": "{{serverId}}", "kinds": ["masque_tunnel"], "after_sequence": {{afterSequence}}, "timeout_ms": 30000}""",
                cancellationToken);
            Assert.IsFalse(result.IsError, result.TextContent.FirstOrDefault());
            return result.StructuredContent!.Value.GetProperty("event");
        }

        public ValueTask DisposeAsync() => servers.DisposeAsync();
    }
}
