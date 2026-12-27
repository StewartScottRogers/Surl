using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Surl.Api;

namespace Surl.Mcp;

// BL-3047, ADR-0234: start_server serves memcached and memcacheds, over real loopback sockets on port 0.
[TestClass]
public sealed class MemcachedMcpTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60000)]
    public async Task StartServer_MemcachedAndMemcacheds_AnItemStoredOverTcpAndOverTlsIsReadBack()
    {
        var token = TestContext.CancellationToken;
        var bound = new TaskCompletionSource<IReadOnlyDictionary<string, int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var servers = new RunningSurlServers(
            new SurlMcpHostSettings(),
            TextWriter.Null,
            TimeProvider.System,
            async (options, cancellationToken) =>
            {
                options.AreExtensionsTurnedOn = true;
                var server = await SurlServer.StartAsync(options, cancellationToken);
                bound.SetResult(server.BoundUrls.ToDictionary(url => url.Scheme, url => url.Port));
                return server;
            });

        var started = await McpTestHost.CallAsync(
            StartServerTool.Create(servers),
            """{"listen_urls": ["memcached://127.0.0.1:0", "memcacheds://127.0.0.1:0"], "arguments": ["--allow-anonymous", "--self-signed"]}""",
            token);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        var ports = await bound.Task.WaitAsync(token);
        using var plain = new TcpClient();
        await plain.ConnectAsync("127.0.0.1", ports["memcached"], token);
        using var secured = new TcpClient();
        await secured.ConnectAsync("127.0.0.1", ports["memcacheds"], token);
        // The certificate is pinned by Surl.Api's own test of this exchange; here any is taken.
        await using var tls = new SslStream(secured.GetStream(), false, (_, _, _, _) => true);
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "127.0.0.1" }, token);

        Assert.AreEqual("STORED\r\n", await ExchangeAsync(plain.GetStream(), "set k 0 0 3\r\none\r\n", "\r\n"));
        Assert.AreEqual("STORED\r\n", await ExchangeAsync(tls, "set j 0 0 3\r\ntwo\r\n", "\r\n"));
        Assert.AreEqual("VALUE j 0 3\r\ntwo\r\nEND\r\n", await ExchangeAsync(plain.GetStream(), "get j\r\n", "END\r\n"));
        Assert.AreEqual("VALUE k 0 3\r\none\r\nEND\r\n", await ExchangeAsync(tls, "get k\r\n", "END\r\n"));
    }

    // Writes the request and reads until the reply ends as given.
    private async Task<string> ExchangeAsync(Stream stream, string request, string ending)
    {
        var token = TestContext.CancellationToken;
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), token);
        await stream.FlushAsync(token);
        var reply = new StringBuilder();
        var buffer = new byte[512];

        while (!reply.ToString().EndsWith(ending, StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, token);
            Assert.AreNotEqual(0, read, "The server closed the connection after: " + reply);
            reply.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }

        return reply.ToString();
    }
}
