using System.Net.Sockets;
using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a test uses a <see cref="SurlServer"/> as the cache behind a program that caches in memcached (BL-3049):
/// it seeds an item before the program runs and reads what the program cached afterwards, without speaking memcached
/// itself. The program here reads <c>price:42</c>, misses <c>price:7</c> and caches it; upstream curl speaks no
/// memcached. The same code is on the wiki page <c>Memcached-As-A-Stand-In.md</c>.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInMemcachedRecipeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60000)]
    public async Task ProgramCachesInMemcached_TheTestSeedsAndReadsTheItems()
    {
        var options = new SurlServerOptions
        {
            AllowAnonymous = true,
            AreExtensionsTurnedOn = true,
            MemcachedItems = [new SurlMemcachedSeed("price:42", "19.99")],
        };
        options.ListenUrls.Add("memcached://127.0.0.1:0");
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);

        // In a real test, the code under test runs here.
        var seen = await RunProgramAsync(server.BoundUrls[0].Port);

        Assert.AreEqual("VALUE price:42 0 5\r\n19.99\r\nEND\r\nEND\r\nSTORED\r\n", seen);
        var cached = await server.MemcachedItems.GetAsync("price:7", TestContext.CancellationToken);
        Assert.AreEqual("5.00", cached.Text);
        Assert.IsNotNull(cached.Info.ExpiresAt);
        var page = await server.MemcachedItems.ListAsync("price:*", cancellationToken: TestContext.CancellationToken);
        CollectionAssert.AreEqual(new[] { "price:42", "price:7" }, page.Items.Select(item => item.Key).ToArray());
    }

    private async Task<string> RunProgramAsync(int port)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync("get price:42\r\nget price:7\r\nset price:7 0 300 4\r\n5.00\r\nquit\r\n"u8.ToArray(), TestContext.CancellationToken);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        return await reader.ReadToEndAsync(TestContext.CancellationToken);
    }
}
