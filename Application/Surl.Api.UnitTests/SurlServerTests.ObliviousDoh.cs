using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Hpke;

namespace Surl.Api;

// BL-2735 (ADR-0222 decision 6): the Oblivious DoH target through SurlServerOptions, over the fake listener.
public sealed partial class SurlServerTests
{
    private const string OdohZone = "$TTL 3600\n@ IN SOA ns.test. host.test. 1 7200 3600 1209600 300\na IN A 192.0.2.1\n";

    // The key as 64 hex digits, the one a test sets in OdohKey.
    private const string OdohPrivateKeyHex = "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20";

    // A query for a.test, type A, class IN, ID 0x1234, RD set (RFC 1035 section 4.1).
    private static readonly byte[] OdohDnsQuery = Convert.FromHexString("123401000001000000000000" + "0161047465737400" + "00010001");

    [TestMethod]
    public async Task OdohTarget_WithAKeyAndSeed_ServesTheConfigsOfThatKeyAndOpensASealedQuery()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(OdohOptions(), seams.Host, TestContext.CancellationToken);

        var configsResponse = await ServeOverTlsAsync(seams, HttpRequest("GET", "/.well-known/odohconfigs", [], null));
        var configs = BodyOf(configsResponse);
        var (queryBody, context, queryPlaintext) = SealOdohQuery(configs);
        var queryResponse = await ServeOverTlsAsync(seams, HttpRequest("POST", "/dns-query", queryBody, "application/oblivious-dns-message"));

        StringAssert.StartsWith(Encoding.ASCII.GetString(configsResponse), "HTTP/1.1 200");
        var publicKey = configs[^32..];
        CollectionAssert.AreEqual(PublicKeyOf(Convert.FromHexString(OdohPrivateKeyHex)), publicKey);
        StringAssert.StartsWith(Encoding.ASCII.GetString(queryResponse), "HTTP/1.1 200");
        var opened = OpenOdohResponse(BodyOf(queryResponse), context, queryPlaintext);
        var length = (opened[0] << 8) | opened[1];
        CollectionAssert.AreEqual(new byte[] { 192, 0, 2, 1 }, opened[2..(2 + length)][^4..]);
    }

    // Two real instances on loopback: a proxy relays the sealed query to the target over TLS it does not verify.
    [TestMethod]
    public async Task OdohProxy_RelaysASealedQueryToTheTargetAndTheAnswerOpens()
    {
        var targetOptions = OdohOptions();
        targetOptions.ListenUrls.Clear();
        targetOptions.ListenUrls.Add("dns://127.0.0.1:0");
        var proxyOptions = OdohOptions();
        proxyOptions.OdohTarget = false;
        proxyOptions.OdohKey = null;
        proxyOptions.OdohSeed = null;
        proxyOptions.OdohProxy = true;
        proxyOptions.OdohProxyInsecure = true;
        proxyOptions.DnsZones = [];
        await using var target = await SurlServer.StartAsync(targetOptions, TestContext.CancellationToken);
        await using var proxy = await SurlServer.StartAsync(proxyOptions, TestContext.CancellationToken);
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var client = new HttpClient(handler);

        var configs = await client.GetByteArrayAsync(
            $"https://127.0.0.1:{target.BoundUrl.Port}/.well-known/odohconfigs", TestContext.CancellationToken);
        var (queryBody, context, queryPlaintext) = SealOdohQuery(configs);
        using var content = new ByteArrayContent(queryBody);
        content.Headers.ContentType = new("application/oblivious-dns-message");
        using var response = await client.PostAsync(
            $"https://127.0.0.1:{proxy.BoundUrl.Port}/odoh-proxy?targethost=127.0.0.1:{target.BoundUrl.Port}&targetpath=/dns-query",
            content,
            TestContext.CancellationToken);

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        var opened = OpenOdohResponse(await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken), context, queryPlaintext);
        var length = (opened[0] << 8) | opened[1];
        CollectionAssert.AreEqual(new byte[] { 192, 0, 2, 1 }, opened[2..(2 + length)][^4..]);
    }

    [TestMethod]
    public async Task OdohTarget_NotSet_ServesNoConfigs()
    {
        var seams = new ApiTestSeams();
        var options = OdohOptions();
        options.OdohTarget = false;
        options.OdohKey = null;
        options.OdohSeed = null;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var response = await ServeOverTlsAsync(seams, HttpRequest("GET", "/.well-known/odohconfigs", [], null));

        StringAssert.StartsWith(Encoding.ASCII.GetString(response), "HTTP/1.1 404");
    }

    [TestMethod]
    public async Task OdohKey_NotHexOfTheRightLength_RefusesTheStartNamingTheFileAndNotTheKey()
    {
        var options = OdohOptions();
        options.OdohKey = "not-a-key-zzzz";

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(Surl.Protocol.Abstractions.SurlExitCode.CouldNotReadFile, exception.ExitCode);
        StringAssert.Contains(exception.Message, ObliviousDohArguments.KeyPath);
        Assert.DoesNotContain("not-a-key", exception.Message);
    }

    [TestMethod]
    public async Task OdohProxyInsecure_WithoutOdohProxy_IsSurlsRefusal()
    {
        var options = OdohOptions();
        options.OdohProxyInsecure = true;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(Surl.Protocol.Abstractions.SurlExitCode.FailedInit, exception.ExitCode);
        StringAssert.Contains(exception.Message, "--odoh-proxy-insecure: needs --odoh-proxy");
    }

    [TestMethod]
    public async Task OdohProxyAndSeed_Set_WarnOnLog()
    {
        var log = new StringWriter();
        var options = OdohOptions();
        options.OdohProxy = true;
        options.OdohProxyInsecure = true;
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        StringAssert.Contains(log.ToString(), "--odoh-seed makes the Oblivious DoH key");
        StringAssert.Contains(log.ToString(), "--odoh-proxy-insecure lets the Oblivious DoH proxy trust any target certificate");
    }

    // The dns listener is implicit TLS under --dns-transport https; the fake connection upgrades without touching the bytes.
    private async Task<byte[]> ServeOverTlsAsync(ApiTestSeams seams, byte[] clientBytes)
    {
        var connection = new FakeConnection(clientBytes, carriesTls: true);
        seams.ListenerFactory.Accept("dns", connection);
        await connection.Disposed.WaitAsync(ExchangeTimeLimit, TestContext.CancellationToken);

        return connection.WrittenToClient;
    }

    private static SurlServerOptions OdohOptions()
    {
        var options = LookupOptions("dns://127.0.0.1:0");
        options.SelfSigned = true;
        options.AdditionalArguments.Add("--dns-transport");
        options.AdditionalArguments.Add("https");
        options.OdohTarget = true;
        options.OdohKey = OdohPrivateKeyHex;
        options.OdohSeed = 7;
        options.DnsZones = [new SurlDnsZone("test", OdohZone)];

        return options;
    }

    private static byte[] HttpRequest(string method, string path, byte[] body, string? contentType)
    {
        var head = $"{method} {path} HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n"
            + (contentType is null ? string.Empty : $"Content-Type: {contentType}\r\nContent-Length: {body.Length}\r\n") + "\r\n";

        return [.. Encoding.ASCII.GetBytes(head), .. body];
    }

    private static byte[] BodyOf(byte[] response)
    {
        var end = response.AsSpan().IndexOf("\r\n\r\n"u8);
        Assert.IsGreaterThanOrEqualTo(0, end, "no head in the response");

        return response[(end + 4)..];
    }

    private static byte[] PublicKeyOf(byte[] privateKey) => HpkeBaseMode.ComputePublicKey(privateKey);

    // RFC 9230 section 6.2, as the conformance test BL-2806 seals it.
    private static (byte[] Body, HpkeContext Context, byte[] Plaintext) SealOdohQuery(byte[] configs)
    {
        var contents = configs[6..];
        var pseudorandomKey = HMACSHA256.HashData(new byte[32], contents);
        var keyId = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh key id"u8, 0x01]);
        byte[] plaintext = [(byte)(OdohDnsQuery.Length >> 8), (byte)OdohDnsQuery.Length, .. OdohDnsQuery, 0, 0];
        var context = HpkeBaseMode.SetupBaseS(contents[^32..], "odoh query"u8, HpkeAead.Aes128Gcm, RandomNumberGenerator.GetBytes(32), out byte[] enc);
        byte[] aad = [0x01, 0, (byte)keyId.Length, .. keyId];
        byte[] encrypted = [.. enc, .. context.Seal(aad, plaintext)];
        byte[] body = [0x01, 0, (byte)keyId.Length, .. keyId, (byte)(encrypted.Length >> 8), (byte)encrypted.Length, .. encrypted];

        return (body, context, plaintext);
    }

    private static byte[] OpenOdohResponse(byte[] responseBody, HpkeContext context, byte[] queryPlaintext)
    {
        Assert.AreEqual(0x02, responseBody[0]);
        var nonceLength = (responseBody[1] << 8) | responseBody[2];
        var responseNonce = responseBody[3..(3 + nonceLength)];
        var encrypted = responseBody[(5 + nonceLength)..];
        var secret = context.Export("odoh response"u8, 16);
        byte[] salt = [.. queryPlaintext, (byte)(nonceLength >> 8), (byte)nonceLength, .. responseNonce];
        var pseudorandomKey = HMACSHA256.HashData(salt, secret);
        var key = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh key"u8, 0x01])[..16];
        var nonce = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh nonce"u8, 0x01])[..12];
        byte[] aad = [0x02, (byte)(nonceLength >> 8), (byte)nonceLength, .. responseNonce];
        var plaintext = new byte[encrypted.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, encrypted[..^16], encrypted[^16..], plaintext, aad);

        return plaintext;
    }
}
