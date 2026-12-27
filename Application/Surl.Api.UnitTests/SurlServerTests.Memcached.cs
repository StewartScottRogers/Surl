using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Surl.Api;

// BL-3047, ADR-0234: memcached and memcacheds started through Surl.Api over real loopback sockets on port 0. The bytes
// are memcached's text protocol, doc/protocol.txt of 1.6.39.
public sealed partial class SurlServerTests
{
    private const string MemcachedUrl = "memcached://127.0.0.1:0";
    private const string MemcachedsUrl = "memcacheds://127.0.0.1:0";

    [TestMethod]
    [Timeout(60000)]
    public async Task StartAsync_MemcachedAndMemcacheds_AnItemStoredOverEachIsReadBackOverTheOther()
    {
        var options = ApiTestSeams.Options(MemcachedUrl, MemcachedsUrl);
        options.AllowAnonymous = true;
        options.SelfSigned = true;
        options.AreExtensionsTurnedOn = true;
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);

        var storedOverTcp = await MemcachedAsync(server, "memcached", "set plain 0 0 3\r\none\r\n");
        var storedOverTls = await MemcachedAsync(server, "memcacheds", "set secured 7 0 3\r\ntwo\r\n");
        var readOverTcp = await MemcachedAsync(server, "memcached", "get secured\r\n");
        var readOverTls = await MemcachedAsync(server, "memcacheds", "get plain\r\n");

        Assert.AreEqual("STORED\r\n", storedOverTcp);
        Assert.AreEqual("STORED\r\n", storedOverTls);
        Assert.AreEqual("VALUE secured 7 3\r\ntwo\r\nEND\r\n", readOverTcp);
        Assert.AreEqual("VALUE plain 0 3\r\none\r\nEND\r\n", readOverTls);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task ResetAndRestoreAsync_MemcachedItemsBesideRedisKeys_EachStoreKeepsItsOwn()
    {
        const string item = "VALUE k 0 4\r\nitem\r\nEND\r\n";
        const string key = "$3\r\nkey\r\n+OK\r\n";
        var token = TestContext.CancellationToken;
        var options = ApiTestSeams.Options(MemcachedUrl, "redis://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.AreExtensionsTurnedOn = true;
        await using var server = await SurlServer.StartAsync(options, token);
        await server.Keys.SetAsync("k", "key", cancellationToken: token);

        await MemcachedAsync(server, "memcached", "set k 0 0 4\r\nitem\r\n");
        var keyBesideTheItem = await RedisGetKAsync(server);
        var snapshot = await server.SnapshotAsync(token);
        await MemcachedAsync(server, "memcached", "flush_all\r\n");
        var keyAfterFlush = await RedisGetKAsync(server);
        await server.RestoreAsync(snapshot, token);
        var itemRestored = await MemcachedAsync(server, "memcached", "get k\r\n");
        await server.ResetAsync(token);
        var itemAfterReset = await MemcachedAsync(server, "memcached", "get k\r\n");
        var keyAfterReset = await RedisGetKAsync(server);
        await server.RestoreAsync(snapshot, token);

        Assert.AreEqual(key, keyBesideTheItem);
        Assert.AreEqual(key, keyAfterFlush);
        Assert.AreEqual(item, itemRestored);
        Assert.AreEqual("END\r\n", itemAfterReset);
        Assert.AreEqual("$-1\r\n+OK\r\n", keyAfterReset);
        Assert.AreEqual(item, await MemcachedAsync(server, "memcached", "get k\r\n"));
        Assert.AreEqual(key, await RedisGetKAsync(server));
    }

    private Task<string> RedisGetKAsync(SurlServer server) => MemcachedAsync(server, "redis", "GET k\r\n", "QUIT\r\n");

    // Sends the request, then quit (QUIT for Redis), and reads all the server writes before it closes, over TLS
    // pinned to the self-signed certificate when the scheme is memcacheds.
    private async Task<string> MemcachedAsync(SurlServer server, string scheme, string request, string quit = "quit\r\n")
    {
        var token = TestContext.CancellationToken;
        var url = server.BoundUrls.Single(bound => bound.Scheme == scheme);
        using var client = new TcpClient();
        await client.ConnectAsync(url.Host, url.Port, token);
        Stream stream = client.GetStream();

        if (scheme == "memcacheds")
        {
            var pinned = X509Certificate2.CreateFromPem(server.SelfSignedCertificatePem!);
            var tls = new SslStream(stream, false, (_, certificate, _, _) => TrustsOnly(pinned, certificate as X509Certificate2));
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "127.0.0.1" }, token);
            stream = tls;
        }

        await using (stream)
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(request + quit), token);
            await stream.FlushAsync(token);
            using var answered = new MemoryStream();
            await stream.CopyToAsync(answered, token);
            return Encoding.ASCII.GetString(answered.ToArray());
        }
    }
}
