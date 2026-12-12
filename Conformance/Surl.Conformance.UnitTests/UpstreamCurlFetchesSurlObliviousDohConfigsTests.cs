using System.Security.Cryptography;
using System.Text;
using Surl.Api;
using Surl.Cryptography.Hpke;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build fetches the Oblivious DoH configuration from a live, in-process <see cref="SurlServer"/> and
/// posts a sealed query to it (ADR-0222 oracle paragraph; BL-2806). Upstream curl 8.21.0 has no <c>--odoh-*</c> option and cannot
/// seal a query, so curl only does what it can: <c>GET /.well-known/odohconfigs</c> and <c>POST /dns-query</c> with
/// <c>Content-Type: application/oblivious-dns-message</c> and <c>--data-binary @file</c>. The test makes the sealed query itself
/// from RFC 9230 section 6.2, with the HPKE library, seals it to the key in the configs curl fetched, and opens the answer.
/// The requests curl sends were recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-12 (Fixtures/README.md); each test
/// checks that curl sent those bytes again, with the host and the content length replaced. Inconclusive where no pinned build
/// is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlFetchesSurlObliviousDohConfigsTests
{
    private const string QueryMediaType = "application/oblivious-dns-message";

    private const string Zone =
        "$TTL 3600\n@ IN SOA ns.test. host.test. 1 7200 3600 1209600 300\na IN A 192.0.2.1\n";

    // A query for a.test, type A, class IN, ID 0x1234, RD set, written by hand from RFC 1035 section 4.1.
    private static readonly byte[] DnsQuery = Convert.FromHexString("123401000001000000000000" + "0161047465737400" + "00010001");

    private static readonly byte[] ZoneAnswerAddress = [192, 0, 2, 1];

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DisposeFiles()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    public async Task ConfigsGet_ExitsZeroAndWritesTheServedConfigsByteForByte()
    {
        await using var target = await StartAsync();
        var configsFile = Path.Combine(NewFolder(), "configs.bin");

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-o", configsFile, target.UrlOf(".well-known/odohconfigs")]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var configs = await File.ReadAllBytesAsync(configsFile, TestContext.CancellationToken);
        AssertAreTheConfigsOfOneX25519Suite(configs);
        AssertCurlSentTheRecordedRequest(target, "odoh-configs-get", expectedBody: []);
        await AssertTheServerServesTheSameConfigsAsync(target, configs);
    }

    [TestMethod]
    public async Task SealedQueryPost_ExitsZeroWith200AndAResponseTheTestClientOpens()
    {
        await using var target = await StartAsync();
        var folder = NewFolder();
        var configs = await FetchConfigsAsync(target, folder);
        var (queryBody, context, queryPlaintext) = SealQuery(configs);
        var queryFile = Path.Combine(folder, "query.bin");
        var responseFile = Path.Combine(folder, "response.bin");
        await File.WriteAllBytesAsync(queryFile, queryBody, TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [
            .. CurlBase, "-w", "%{http_code} %{content_type}", "-o", responseFile, "-H", "Content-Type: " + QueryMediaType,
            "--data-binary", "@" + queryFile, target.UrlOf("dns-query")]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("200 " + QueryMediaType, Encoding.ASCII.GetString(result.StandardOutput));
        var responseBody = await File.ReadAllBytesAsync(responseFile, TestContext.CancellationToken);
        var opened = OpenResponse(responseBody, context, queryPlaintext);
        var length = (opened[0] << 8) | opened[1];
        CollectionAssert.AreEqual(ZoneAnswerAddress, opened[2..(2 + length)][^4..]);
        AssertCurlSentTheRecordedRequest(target, "odoh-query-post", queryBody);
    }

    [TestMethod]
    public async Task SealedQueryPostWithAnotherKeyId_ExitsZeroWith401()
    {
        await using var target = await StartAsync();
        var folder = NewFolder();
        var configs = await FetchConfigsAsync(target, folder);
        var (queryBody, _, _) = SealQuery(configs, keyIdFlip: 0x5A);
        var queryFile = Path.Combine(folder, "query.bin");
        await File.WriteAllBytesAsync(queryFile, queryBody, TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [
            .. CurlBase, "-w", "%{http_code}", "-o", NullDevice, "-H", "Content-Type: " + QueryMediaType,
            "--data-binary", "@" + queryFile, target.UrlOf("dns-query")]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("401", Encoding.ASCII.GetString(result.StandardOutput));
    }

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    // The pinned Windows build checks revocation and the test authority publishes none, so each run adds --ssl-no-revoke
    // beside --cacert (ADR-0010); OpenSSL builds ignore it. The pinned Linux and macOS builds carry HTTP/2 and offer h2 in
    // ALPN, so --http1.1 pins the exchange the recorded fixtures describe on every platform.
    private string[] CurlBase => ["-sS", "--http1.1", "--ssl-no-revoke", "--cacert", authority!.CaCertificateFile];

    private TestCertificateAuthority? authority;

    // RFC 9230 section 5: a two-byte list length, then version 0x0001, a two-byte length, then kem 0x0020, kdf 0x0001,
    // aead 0x0001 and the 32-byte public key with a two-byte length.
    private static void AssertAreTheConfigsOfOneX25519Suite(byte[] configs)
    {
        Assert.HasCount(2 + 4 + 8 + 32, configs);
        Assert.AreEqual(configs.Length - 2, (configs[0] << 8) | configs[1]);
        CollectionAssert.AreEqual(Convert.FromHexString("00010028" + "0020" + "0001" + "0001" + "0020"), configs[2..14]);
    }

    // encrypt_query_body (RFC 9230 section 6.2): HPKE base mode to the configured key, the message type and key id as
    // associated data. The key id is Expand(Extract("", contents), "odoh key id", 32) over the configuration contents.
    private static (byte[] Body, HpkeContext Context, byte[] Plaintext) SealQuery(byte[] configs, byte keyIdFlip = 0)
    {
        var contents = configs[6..];
        var publicKey = contents[^32..];
        var pseudorandomKey = HMACSHA256.HashData(new byte[32], contents);
        var keyId = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh key id"u8, 0x01]);
        keyId[0] ^= keyIdFlip;
        byte[] plaintext = [(byte)(DnsQuery.Length >> 8), (byte)DnsQuery.Length, .. DnsQuery, 0, 0];
        var context = HpkeBaseMode.SetupBaseS(publicKey, "odoh query"u8, HpkeAead.Aes128Gcm, RandomNumberGenerator.GetBytes(32), out byte[] enc);
        byte[] aad = [0x01, (byte)(keyId.Length >> 8), (byte)keyId.Length, .. keyId];
        byte[] encrypted = [.. enc, .. context.Seal(aad, plaintext)];
        byte[] body = [0x01, (byte)(keyId.Length >> 8), (byte)keyId.Length, .. keyId, (byte)(encrypted.Length >> 8), (byte)encrypted.Length, .. encrypted];

        return (body, context, plaintext);
    }

    // decrypt_response_body (RFC 9230 section 6.2): the secret is the context's export, the salt the query plaintext and the
    // response nonce, with HKDF over HMAC-SHA256 written out as RFC 5869 gives it.
    private static byte[] OpenResponse(byte[] responseBody, HpkeContext context, byte[] queryPlaintext)
    {
        Assert.AreEqual(0x02, responseBody[0], "message_type of a response");
        var nonceLength = (responseBody[1] << 8) | responseBody[2];
        var responseNonce = responseBody[3..(3 + nonceLength)];
        var encryptedLength = (responseBody[3 + nonceLength] << 8) | responseBody[4 + nonceLength];
        var encrypted = responseBody[(5 + nonceLength)..];
        Assert.HasCount(encryptedLength, encrypted);
        var secret = context.Export("odoh response"u8, 16);
        byte[] salt = [.. queryPlaintext, (byte)(responseNonce.Length >> 8), (byte)responseNonce.Length, .. responseNonce];
        var pseudorandomKey = HMACSHA256.HashData(salt, secret);
        var key = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh key"u8, 0x01])[..16];
        var nonce = HMACSHA256.HashData(pseudorandomKey, (byte[])[.. "odoh nonce"u8, 0x01])[..12];
        byte[] aad = [0x02, (byte)(nonceLength >> 8), (byte)nonceLength, .. responseNonce];
        var plaintext = new byte[encrypted.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, encrypted[..^16], encrypted[^16..], plaintext, aad);

        return plaintext;
    }

    // What curl sent must be the head of the recorded request, with the recorder's host and content length replaced, and the
    // body it was given.
    private static void AssertCurlSentTheRecordedRequest(Target target, string fixture, byte[] expectedBody)
    {
        using var stream = typeof(UpstreamCurlFetchesSurlObliviousDohConfigsTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var recordedHead = recorded[..(recorded.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)];
        var recordedHost = recordedHead.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));
        var expectedHead = recordedHead.Replace(recordedHost, $"Host: 127.0.0.1:{target.Port}");
        expectedHead = System.Text.RegularExpressions.Regex.Replace(expectedHead, @"Content-Length: \d+", $"Content-Length: {expectedBody.Length}");
        var expected = expectedHead + Encoding.Latin1.GetString(expectedBody);

        var received = target.Server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "surl-odoh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        disposables.Add(new FolderRemover(folder));

        return folder;
    }

    private async Task<Target> StartAsync()
    {
        authority = TestCertificateAuthority.Create();
        disposables.Add(authority);
        var options = new SurlServerOptions
        {
            RecordExchanges = true,
            CertificateFile = authority.ServerCertificateFile,
            KeyFile = authority.ServerKeyFile,
            DnsZones = [new SurlDnsZone("test", Zone)],
        };
        options.ListenUrls.Add("dns://127.0.0.1:0");
        foreach (var argument in new[] { "--dns-transport", "https", "--odoh-target", "--odoh-seed", "1" })
        {
            options.AdditionalArguments.Add(argument);
        }

        return new Target(await SurlServer.StartAsync(options, TestContext.CancellationToken));
    }

    private async Task<byte[]> FetchConfigsAsync(Target target, string folder)
    {
        var configsFile = Path.Combine(folder, "configs.bin");
        var result = await PinnedUpstreamCurl.RunAsync(TestContext, [.. CurlBase, "-o", configsFile, target.UrlOf(".well-known/odohconfigs")]);
        Assert.AreEqual(0, result.ExitCode, result.StandardError);

        return await File.ReadAllBytesAsync(configsFile, TestContext.CancellationToken);
    }

    private async Task AssertTheServerServesTheSameConfigsAsync(Target target, byte[] curlsConfigs)
    {
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var client = new HttpClient(handler);
        var served = await client.GetByteArrayAsync(target.UrlOf(".well-known/odohconfigs"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(served, curlsConfigs);
    }

    private sealed record Target(SurlServer Server) : IAsyncDisposable
    {
        public int Port => Server.BoundUrl.Port;

        public string UrlOf(string path) => $"https://127.0.0.1:{Port}/{path}";

        public ValueTask DisposeAsync() => Server.DisposeAsync();
    }

    private sealed class FolderRemover(string folder) : IDisposable
    {
        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
