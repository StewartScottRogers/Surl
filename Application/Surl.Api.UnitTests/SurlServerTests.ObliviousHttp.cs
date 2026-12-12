using Surl.ObliviousHttp;
using Surl.Protocol.Http;

namespace Surl.Api;

// BL-2682 (ADR-0215 decision 7): the Oblivious HTTP gateway and relay through SurlServerOptions, on real loopback instances. The key
// is in-memory hex text the options hold; the client is Surl.ObliviousHttp's own, sealing to the public key the instance serves.
public sealed partial class SurlServerTests
{
    private const string OhttpPrivateKeyHex = "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20";

    private static SurlServerOptions OhttpGatewayOptions()
    {
        var options = new SurlServerOptions { AllowAnonymous = true, RecordExchanges = true, OhttpGatewayPath = "/gateway", OhttpKey = OhttpPrivateKeyHex };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Files["hello.txt"] = "hello"u8.ToArray();

        return options;
    }

    private async Task<(int Status, byte[] Content)> SealAndPostAsync(HttpClient client, string keysUrl, string postUrl)
    {
        var keys = await client.GetByteArrayAsync(keysUrl, TestContext.CancellationToken);
        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(keys, out var configurations));
        var configuration = Assert.ContainsSingle(configurations);
        var gatewayKey = new OhttpGatewayKey(configuration.KeyId, Convert.FromHexString(OhttpPrivateKeyHex));
        CollectionAssert.AreEqual(gatewayKey.PublicKey, configuration.PublicKey);
        var sealedRequest = new ObliviousGatewayTestClient(gatewayKey).Seal(ObliviousGatewayTestClient.Get("/hello.txt"));
        using var content = new ByteArrayContent(sealedRequest.Message);
        content.Headers.ContentType = new("message/ohttp-req");
        using var response = await client.PostAsync(postUrl, content, TestContext.CancellationToken);

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("message/ohttp-res", response.Content.Headers.ContentType?.MediaType);
        var (status, _, inner) = ObliviousGatewayTestClient.Open(sealedRequest, await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken));

        return (status, inner);
    }

    [TestMethod]
    public async Task OhttpGateway_WithAKey_ServesItsKeyConfigurationAndOpensASealedGetOfAFile()
    {
        await using var gateway = await SurlServer.StartAsync(OhttpGatewayOptions(), TestContext.CancellationToken);
        using var client = new HttpClient();
        var url = $"http://127.0.0.1:{gateway.BoundUrl.Port}/gateway";

        var (status, content) = await SealAndPostAsync(client, url, url);

        Assert.AreEqual(200, status);
        CollectionAssert.AreEqual("hello"u8.ToArray(), content);
    }

    [TestMethod]
    public async Task OhttpRelay_InFrontOfAGatewayInstance_ForwardsTheSealedRequestAndTheAnswerOpens()
    {
        await using var gateway = await SurlServer.StartAsync(OhttpGatewayOptions(), TestContext.CancellationToken);
        var relayOptions = new SurlServerOptions { AllowAnonymous = true };
        relayOptions.ListenUrls.Add("http://127.0.0.1:0");
        relayOptions.OhttpRelays.Add(new SurlObliviousRelay("/relay", $"http://127.0.0.1:{gateway.BoundUrl.Port}/gateway"));
        await using var relay = await SurlServer.StartAsync(relayOptions, TestContext.CancellationToken);
        using var client = new HttpClient();

        var (status, content) = await SealAndPostAsync(
            client, $"http://127.0.0.1:{gateway.BoundUrl.Port}/gateway", $"http://127.0.0.1:{relay.BoundUrl.Port}/relay");

        Assert.AreEqual(200, status);
        CollectionAssert.AreEqual("hello"u8.ToArray(), content);
        Assert.IsTrue(gateway.Exchanges.Any(exchange => System.Text.Encoding.Latin1.GetString(exchange.Received).StartsWith("POST /gateway", StringComparison.Ordinal)));
    }

    // ADR-0215 Amendment 4: no second loopback check is needed; the origin connector's rule refuses a gateway beyond loopback as a 502.
    [TestMethod]
    public async Task OhttpRelay_ToAGatewayBeyondLoopback_IsRefusedByTheConnectorAs502()
    {
        var options = new SurlServerOptions { AllowAnonymous = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.OhttpRelays.Add(new SurlObliviousRelay("/relay", "http://203.0.113.5:80/gateway"));
        await using var relay = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        using var client = new HttpClient();
        using var content = new ByteArrayContent([1, 2, 3]);
        content.Headers.ContentType = new("message/ohttp-req");

        using var response = await client.PostAsync($"http://127.0.0.1:{relay.BoundUrl.Port}/relay", content, TestContext.CancellationToken);

        Assert.AreEqual(System.Net.HttpStatusCode.BadGateway, response.StatusCode);
    }

    [TestMethod]
    public async Task OhttpSeed_Given_WarnsOnTheLogAndNeverWritesTheKey()
    {
        var log = new StringWriter();
        var options = OhttpGatewayOptions();
        options.OhttpSeed = 3;
        options.Log = log;

        await using (await SurlServer.StartAsync(options, TestContext.CancellationToken))
        {
        }

        StringAssert.Contains(log.ToString(), "--ohttp-seed makes the Oblivious HTTP gateway key and every response nonce predictable");
        Assert.DoesNotContain(OhttpPrivateKeyHex, log.ToString());
    }

    [TestMethod]
    public async Task OhttpRelayInsecure_WithAnHttpsRelay_WarnsOnTheLog()
    {
        var log = new StringWriter();
        var options = OhttpGatewayOptions();
        options.OhttpRelays.Add(new SurlObliviousRelay("/relay", "https://127.0.0.1:1/gateway"));
        options.OhttpRelayInsecure = true;
        options.Log = log;

        await using (await SurlServer.StartAsync(options, TestContext.CancellationToken))
        {
        }

        StringAssert.Contains(log.ToString(), "--ohttp-relay-insecure lets the Oblivious HTTP relay trust any gateway certificate");
    }

    [TestMethod]
    public async Task OhttpKey_NotHexDigits_RefusesTheStartNamingOnlyTheInMemoryFile()
    {
        var options = OhttpGatewayOptions();
        options.OhttpKey = "not-the-key-zz";

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(() => SurlServer.StartAsync(options, TestContext.CancellationToken));

        var lines = string.Join('\n', exception.Lines);
        StringAssert.Contains(lines, ObliviousHttpArguments.KeyPath);
        Assert.DoesNotContain("not-the-key-zz", lines);
    }
}
