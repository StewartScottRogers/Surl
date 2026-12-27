using System.Net;
using System.Text;
using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-3048, ADR-0234 decision 11: memcached items seeded, read and listed through Surl.Api and the control endpoint,
// against the memcached server over real loopback sockets on port 0. Expiry is on a clock the test moves.
public sealed partial class SurlServerTests
{
    private static SurlServerOptions MemcachedItemOptions(params string[] listenUrls)
    {
        var options = ApiTestSeams.Options(listenUrls);
        options.AllowAnonymous = true;
        options.AreExtensionsTurnedOn = true;
        options.TimeProvider = new ManualTimeProvider();
        return options;
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task MemcachedItems_SeededChangedOverMemcachedAndReadBack_ShowsFlagsAndExpiry()
    {
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(MemcachedItemOptions(MemcachedUrl), token);

        await server.MemcachedItems.SetAsync("greeting", "hello", TimeSpan.FromHours(1), 9, token);
        var seeded = await MemcachedAsync(server, "memcached", "get greeting\r\n");
        var read = await server.MemcachedItems.GetAsync("greeting", token);
        var stored = await MemcachedAsync(server, "memcached", "set greeting 4 60 3\r\nbye\r\n");
        var changed = await server.MemcachedItems.GetAsync("greeting", token);

        Assert.AreEqual("VALUE greeting 9 5\r\nhello\r\nEND\r\n", seeded);
        Assert.AreEqual("hello", read.Text);
        Assert.AreEqual("greeting", read.Info.Key);
        Assert.AreEqual(9u, read.Info.Flags);
        Assert.AreEqual(5, read.Info.ByteCount);
        Assert.AreEqual(ManualTimeProvider.Start.AddHours(1), read.Info.ExpiresAt);
        Assert.AreEqual("STORED\r\n", stored);
        Assert.AreEqual("bye", changed.Text);
        Assert.AreEqual(4u, changed.Info.Flags);
        Assert.AreEqual(ManualTimeProvider.Start.AddSeconds(60), changed.Info.ExpiresAt);
        Assert.IsGreaterThan(read.Info.Cas, changed.Info.Cas);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task MemcachedItems_ListAsync_PagesMatchingKeysInByteOrder()
    {
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(MemcachedItemOptions(MemcachedUrl), token);
        foreach (var key in new[] { "café:2", "café:1", "tea" })
        {
            await server.MemcachedItems.SetAsync(Encoding.UTF8.GetBytes(key), "x"u8.ToArray(), cancellationToken: token);
        }

        var first = await server.MemcachedItems.ListAsync("café:*", limit: 1, cancellationToken: token);
        var rest = await server.MemcachedItems.ListAsync("café:*", first.Items[0].Key, cancellationToken: token);

        Assert.AreEqual("café:1", first.Items.Single().Key);
        Assert.IsTrue(first.HasMore);
        Assert.AreEqual("café:2", rest.Items.Single().Key);
        Assert.IsFalse(rest.HasMore);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task StartAsync_MemcachedItems_AreHeldFromTheStartAndReturnedByAResetWithExpiryMeasuredAgain()
    {
        var token = TestContext.CancellationToken;
        var options = MemcachedItemOptions(MemcachedUrl);
        var clock = (ManualTimeProvider)options.TimeProvider;
        options.RecordExchanges = true;
        options.MemcachedItems =
        [
            new SurlMemcachedSeed("start", "yes"),
            new SurlMemcachedSeed("raw"u8.ToArray(), "bytes"u8.ToArray(), TimeSpan.FromMinutes(1), 7),
        ];
        await using var server = await SurlServer.StartAsync(options, token);
        var seeds = SeedsOf(server);

        await server.MemcachedItems.SetAsync("runtime", "gone on reset", cancellationToken: token);
        await MemcachedAsync(server, "memcached", "delete start\r\n");
        clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.ThrowsExactlyAsync<SurlNotFoundException>(() => server.MemcachedItems.GetAsync("raw", token));
        await server.ResetAsync(token);
        var page = await server.MemcachedItems.ListAsync("*", cancellationToken: token);

        CollectionAssert.AreEqual(
            new (StoreName, string)[] { (new StoreName("memcached"), "start"), (new StoreName("memcached"), "raw") }, seeds);
        CollectionAssert.AreEqual(new[] { "raw", "start" }, page.Items.Select(item => item.Key).ToArray());
        Assert.AreEqual(clock.GetUtcNow().AddMinutes(1), page.Items[0].ExpiresAt);
        Assert.AreEqual(7u, page.Items[0].Flags);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task MemcachedItems_RefusedSeedsReadsAndListings_ThrowTheirExceptionsAndChangeNothing()
    {
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(MemcachedItemOptions(MemcachedUrl), token);
        var items = server.MemcachedItems;
        var full = new byte[1048576];

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => items.SetAsync("a b", "v", cancellationToken: token));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => items.SetAsync("k", new string('v', 1048577), cancellationToken: token));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => items.SetAsync("k", "v", TimeSpan.FromDays(366), cancellationToken: token));
        for (var index = 0; index < 63; index++)
        {
            await items.SetAsync(Encoding.ASCII.GetBytes($"k{index:D2}"), full, cancellationToken: token);
        }

        var bound = await Assert.ThrowsExactlyAsync<SurlStoreOperationRefusedException>(
            () => items.SetAsync(Encoding.ASCII.GetBytes("k99"), full, cancellationToken: token));
        await Assert.ThrowsExactlyAsync<SurlNotFoundException>(() => items.GetAsync("absent", token));
        await Assert.ThrowsExactlyAsync<SurlReadRefusedException>(() => items.ListAsync("*", limit: 1001, cancellationToken: token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => items.SetAsync("k", "v", cancellationToken: new CancellationToken(true)));

        Assert.AreEqual("memcached", bound.Store.Text);
        Assert.AreEqual("set_item", bound.Operation);
        Assert.HasCount(63, (await items.ListAsync("*", cancellationToken: token)).Items);
    }

    [TestMethod]
    public async Task MemcachedItems_NoMemcachedListenUrl_RefuseASeedAndReadNothing()
    {
        var token = TestContext.CancellationToken;
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, token);

        var refused = await Assert.ThrowsExactlyAsync<SurlStoreOperationRefusedException>(
            () => server.MemcachedItems.SetAsync("k", "v", cancellationToken: token));
        await Assert.ThrowsExactlyAsync<SurlNotFoundException>(() => server.MemcachedItems.GetAsync("k", token));

        Assert.AreEqual("This instance holds no memcached items.", refused.Refusal);
        Assert.IsEmpty((await server.MemcachedItems.ListAsync("*", cancellationToken: token)).Items);
    }

    [TestMethod]
    public async Task MemcachedItems_AStoppedServerOrANullArgument_Throws()
    {
        var token = TestContext.CancellationToken;
        var seams = new ApiTestSeams();
        var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, token);
        var items = server.MemcachedItems;

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => items.SetAsync(null!, "v", cancellationToken: token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => items.SetAsync("k", null!, cancellationToken: token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => items.GetAsync((string)null!, token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => items.ListAsync(null!, cancellationToken: token));
        await server.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => items.SetAsync("k", "v", cancellationToken: token));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => items.GetAsync("k", token));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => items.ListAsync("*", cancellationToken: token));
    }

    [TestMethod]
    public async Task StartAsync_AMemcachedItemWithNoMemcachedListenUrl_RefusesTheStart()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.MemcachedItems = [new SurlMemcachedSeed("k", "v")];

        var refused = await Assert.ThrowsExactlyAsync<SurlStoreOperationRefusedException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual("memcached: set_item was refused: This instance holds no memcached items.", refused.Message);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a\r")]
    [DataRow("a\n")]
    [DataRow("long")]
    [DataRow("null")]
    [DataRow("value")]
    [DataRow("soon")]
    [DataRow("late")]
    public async Task StartAsync_AMisusedMemcachedItem_IsAnArgumentException(string misuse)
    {
        var options = ApiTestSeams.Options(MemcachedUrl);
        options.MemcachedItems =
        [
            misuse switch
            {
                "null" => null!,
                "long" => new SurlMemcachedSeed(new string('k', 251), "v"),
                "value" => new SurlMemcachedSeed("k"u8.ToArray(), new byte[1048577]),
                "soon" => new SurlMemcachedSeed("k", "v", TimeSpan.Zero),
                "late" => new SurlMemcachedSeed("k", "v", TimeSpan.FromDays(366)),
                _ => new SurlMemcachedSeed(misuse, "v"),
            },
        ];

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));
    }

    [TestMethod]
    public void SurlMemcachedSeed_NullTextOrNullOptionList_ThrowsOrIsEmpty()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new SurlMemcachedSeed(null!, "v"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SurlMemcachedSeed("k", null!));
        Assert.IsEmpty(new SurlServerOptions { MemcachedItems = null }.MemcachedItems!);
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task ControlEndpoint_MemcachedItems_AreSeededChangedOverMemcachedAndReadBack()
    {
        var token = TestContext.CancellationToken;
        var tokenFile = Path.Combine(Path.GetTempPath(), $"surl-control-token-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(tokenFile, ControlToken + "\n", token);
        try
        {
            var options = MemcachedItemOptions(MemcachedUrl);
            options.ControlListenUrl = "http://127.0.0.1:0";
            options.ControlTokenFile = tokenFile;
            options.Seeds.Add("memcached:set_item;key=cli;value=from a seed;flags=2");
            await using var server = await SurlServer.StartAsync(options, token);

            // Keys and values are base64, as the control endpoint takes and gives bytes: k, hello, bye, cli, none.
            var seeded = await ControlAsync(server, "set_item", """{"arguments":{"key":"aw==","value":"aGVsbG8=","flags":9,"expiry_milliseconds":60000}}""");
            var read = await MemcachedAsync(server, "memcached", "get k cli\r\n");
            await MemcachedAsync(server, "memcached", "set k 4 0 3\r\nbye\r\n");
            var changed = await ControlAsync(server, "read_item", """{"arguments":{"key":"aw=="}}""");
            var listed = await ControlAsync(server, "list_items", """{"arguments":{"pattern":"*","limit":1}}""");
            var absent = await ControlAsync(server, "read_item", """{"arguments":{"key":"bm9uZQ=="}}""");
            var badLimit = await ControlAsync(server, "list_items", """{"arguments":{"pattern":"*","limit":0}}""");
            var badKey = await ControlAsync(server, "set_item", """{"arguments":{"key":"","value":""}}""");

            Assert.AreEqual(HttpStatusCode.OK, seeded.Status);
            Assert.AreEqual("VALUE k 9 5\r\nhello\r\nVALUE cli 2 11\r\nfrom a seed\r\nEND\r\n", read);
            var item = changed.Body.GetProperty("result");
            Assert.AreEqual("Ynll", item.GetProperty("value").GetString());
            Assert.AreEqual(4, item.GetProperty("flags").GetInt32());
            Assert.AreEqual(3, item.GetProperty("byte_count").GetInt32());
            Assert.AreEqual(JsonValueKind.Null, item.GetProperty("expires_at").ValueKind);
            var page = listed.Body.GetProperty("result");
            Assert.IsTrue(page.GetProperty("has_more").GetBoolean());
            Assert.AreEqual("Y2xp", page.GetProperty("items")[0].GetProperty("key").GetString());
            Assert.AreEqual(HttpStatusCode.Conflict, absent.Status);
            Assert.AreEqual(HttpStatusCode.Conflict, badLimit.Status);
            Assert.AreEqual(HttpStatusCode.BadRequest, badKey.Status);
        }
        finally
        {
            File.Delete(tokenFile);
        }
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> ControlAsync(SurlServer server, string operation, string body)
    {
        var token = TestContext.CancellationToken;
        using var handler = new SocketsHttpHandler { UseProxy = false };
        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server.ControlUrl!, $"/v1/stores/memcached/operations/{operation}"))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", ControlToken);
        using var response = await client.SendAsync(request, token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        return (response.StatusCode, document.RootElement.Clone());
    }
}
