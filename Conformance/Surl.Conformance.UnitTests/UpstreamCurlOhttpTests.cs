using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Surl.Api;
using Surl.Cryptography.Hpke;
using Surl.ObliviousHttp;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build talks to a live, in-process Oblivious HTTP gateway and to a relay in front of it
/// (ADR-0215 decisions 2, 3, 4 and 9; BL-2784). Upstream curl 8.21.0 has no Oblivious HTTP client and cannot encapsulate, so
/// curl only does what it can: <c>GET</c> the key configuration at the gateway path and at <c>/.well-known/ohttp-gateway</c>
/// (RFC 9458 section 3.2; RFC 9540 section 5), and <c>POST</c> a body of <c>Content-Type: message/ohttp-req</c> with
/// <c>--data-binary @file</c> to the relay path. The test seals the inner request itself with <c>Surl.Cryptography.Hpke</c>
/// from RFC 9458 section 4.3, builds its Binary HTTP bytes with <c>Surl.ObliviousHttp</c> (RFC 9292), and opens the answer
/// with RFC 9458 section 4.4. A gateway answers an unknown key id with a plain <c>422</c> (RFC 9458 sections 5.2 and 6.4),
/// which the relay hands back unchanged (ADR-0215 decision 4). Each request curl sends is checked against the bytes recorded with
/// <c>Record-CurlExchange.ps1</c> on 2026-12-12 (Fixtures/README.md), with the host and the content length replaced, and
/// the same recorded bytes are replayed over a socket. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlOhttpTests
{
    private const string RequestMediaType = "message/ohttp-req";

    private const string ResponseMediaType = "message/ohttp-res";

    private static readonly byte[] HelloFile = "hello\n"u8.ToArray();

    private readonly List<IDisposable> disposables = [];

    public TestContext TestContext { get; set; } = null!;

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    [TestCleanup]
    public void DisposeFiles()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    [TestMethod]
    [DataRow("gateway", "ohttp-keys-get")]
    [DataRow(".well-known/ohttp-gateway", "ohttp-keys-well-known-get")]
    public async Task KeysGet_ExitsZeroAndWritesTheKeyConfigurationByteForByte(string path, string fixture)
    {
        await using var pair = await StartPairAsync();
        var keysFile = Path.Combine(NewFolder(), "keys.bin");

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-w", "%{http_code} %{content_type}", "-o", keysFile, pair.GatewayUrl(path));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("200 application/ohttp-keys", Encoding.ASCII.GetString(result.StandardOutput));
        var keys = await File.ReadAllBytesAsync(keysFile, TestContext.CancellationToken);
        AssertIsTheCollectionOfOneX25519Configuration(keys);
        AssertCurlSentTheRecordedRequest(pair.Gateway, fixture, expectedBody: []);
        CollectionAssert.AreEqual(keys, await GetKeysAsync(pair, "gateway"));
    }

    [TestMethod]
    [DataRow("ohttp-keys-get", "gateway")]
    [DataRow("ohttp-keys-well-known-get", ".well-known/ohttp-gateway")]
    public async Task RecordedKeysGet_IsAnsweredWithTheKeyConfiguration(string fixture, string path)
    {
        await using var pair = await StartPairAsync();

        var answer = await ReplayAsync(pair.Gateway, ReadFixtureRequest(fixture, pair.Gateway, []));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "application/ohttp-keys");
        CollectionAssert.AreEqual(await GetKeysAsync(pair, path), answer.Body);
    }

    [TestMethod]
    public async Task SealedPostToTheRelay_ExitsZeroWith200AndAnAnswerThatOpensToTheInnerFile()
    {
        await using var pair = await StartPairAsync();
        var folder = NewFolder();
        var keys = await FetchKeysWithCurlAsync(pair, folder);
        var sealedRequest = SealGetOfHelloFile(keys);
        var requestFile = Path.Combine(folder, "request.bin");
        var responseFile = Path.Combine(folder, "response.bin");
        await File.WriteAllBytesAsync(requestFile, sealedRequest.Message, TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-w", "%{http_code} %{content_type}", "-o", responseFile,
            "-H", "Content-Type: " + RequestMediaType, "--data-binary", "@" + requestFile, pair.RelayUrl("relay"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("200 " + ResponseMediaType, Encoding.ASCII.GetString(result.StandardOutput));
        var inner = OpenResponse(await File.ReadAllBytesAsync(responseFile, TestContext.CancellationToken), sealedRequest);
        Assert.AreEqual(200, inner.Status);
        CollectionAssert.AreEqual(HelloFile, inner.Content);
        AssertCurlSentTheRecordedRequest(pair.Relay, "ohttp-relay-post", sealedRequest.Message);
        AssertTheGatewayWasReachedWithOnlyTheRelaysFields(pair.Gateway, sealedRequest.Message);
    }

    [TestMethod]
    public async Task RecordedPostToTheRelay_WithASealedBody_IsAnsweredWithTheSealedInnerAnswer()
    {
        await using var pair = await StartPairAsync();
        var sealedRequest = SealGetOfHelloFile(await FetchKeysWithCurlAsync(pair, NewFolder()));

        var answer = await ReplayAsync(pair.Relay, ReadFixtureRequest("ohttp-relay-post", pair.Relay, sealedRequest.Message));

        Assert.AreEqual(200, answer.Status, answer.Text);
        StringAssert.Contains(answer.Text, "Content-Type: " + ResponseMediaType);
        var inner = OpenResponse(answer.Body, sealedRequest);
        Assert.AreEqual(200, inner.Status);
        CollectionAssert.AreEqual(HelloFile, inner.Content);
    }

    [TestMethod]
    public async Task PostWithAnUnknownKeyIdToTheRelay_ExitsZeroWithTheGatewaysPlain422()
    {
        await using var pair = await StartPairAsync();
        var requestFile = Path.Combine(NewFolder(), "request.bin");
        await File.WriteAllBytesAsync(requestFile, [.. Enumerable.Range(0, 100).Select(value => (byte)value)], TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-w", "%{http_code}", "-o", NullDevice,
            "-H", "Content-Type: " + RequestMediaType, "--data-binary", "@" + requestFile, pair.RelayUrl("relay"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("422", Encoding.ASCII.GetString(result.StandardOutput));
    }

    [TestMethod]
    public async Task PostOfAnotherMediaTypeToTheRelay_ExitsZeroWith415()
    {
        await using var pair = await StartPairAsync();
        var requestFile = Path.Combine(NewFolder(), "request.bin");
        await File.WriteAllBytesAsync(requestFile, [1, 2, 3], TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--http1.1", "-w", "%{http_code}", "-o", NullDevice,
            "-H", "Content-Type: application/octet-stream", "--data-binary", "@" + requestFile, pair.RelayUrl("relay"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("415", Encoding.ASCII.GetString(result.StandardOutput));
    }

    // RFC 9458 section 3.2: each configuration is a two-byte length then key id, KEM id, public key, and the suites with a
    // two-byte length; Appendix A shows key id 1, KEM 0x0020, then KDF 0x0001 with AEAD 0x0001 and 0x0003.
    private static void AssertIsTheCollectionOfOneX25519Configuration(byte[] keys)
    {
        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(keys, out var configurations));
        Assert.HasCount(1, configurations);
        Assert.AreEqual((byte)1, configurations[0].KeyId);
        Assert.AreEqual(OhttpKeyConfigurationCodec.X25519KemId, configurations[0].KemId);
        Assert.HasCount(32, configurations[0].PublicKey);
        CollectionAssert.Contains(configurations[0].Suites.ToList(), new OhttpSymmetricSuite(0x0001, 0x0001));
    }

    // RFC 9458 section 4.3: info is "message/bhttp request", a zero byte and the seven-byte header (key id, KEM, KDF, AEAD);
    // the message is the header, enc and the sealed Binary HTTP request with empty associated data.
    private static SealedRequest SealGetOfHelloFile(byte[] keys)
    {
        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(keys, out var configurations));
        var configuration = configurations[0];
        byte[] header = [configuration.KeyId, 0x00, 0x20, 0x00, 0x01, 0x00, 0x01];
        byte[] info = [.. "message/bhttp request"u8, 0, .. header];
        var inner = BinaryHttpWriter.WriteRequest(
            new BinaryHttpRequest("GET", "https", "example.test", "/hello.txt", [], ReadOnlyMemory<byte>.Empty, []),
            BinaryHttpLengthKind.Known);
        var context = HpkeBaseMode.SetupBaseS(configuration.PublicKey, info, HpkeAead.Aes128Gcm, RandomNumberGenerator.GetBytes(32), out var enc);

        return new SealedRequest([.. header, .. enc, .. context.Seal([], inner)], context, enc);
    }

    // RFC 9458 section 4.4: secret is the exporter output for "message/bhttp response" of max(Nn, Nk) = 16 bytes; the salt is
    // enc and the response nonce; the AEAD key and nonce come from HKDF over SHA-256 with the labels "key" and "nonce".
    private static BinaryHttpAnswer OpenResponse(byte[] response, SealedRequest sealedRequest)
    {
        const int nonceLength = 16;
        var responseNonce = response[..nonceLength];
        var secret = sealedRequest.Context.Export("message/bhttp response"u8, nonceLength);
        var pseudorandomKey = HKDF.Extract(HashAlgorithmName.SHA256, secret, [.. sealedRequest.Enc, .. responseNonce]);
        var key = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, 16, "key"u8.ToArray());
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, 12, "nonce"u8.ToArray());
        var sealedBytes = response[nonceLength..];
        var plaintext = new byte[sealedBytes.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, sealedBytes[..^16], sealedBytes[^16..], plaintext);

        return BinaryHttpAnswer.Read(plaintext);
    }

    // What curl sent must be the recorded request, with the recorder's host and the content length replaced, and the body it was given.
    private static void AssertCurlSentTheRecordedRequest(SurlServer server, string fixture, byte[] expectedBody)
    {
        var expected = Encoding.Latin1.GetString(ReadFixtureRequest(fixture, server, expectedBody));
        var received = server.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received)).ToList();
        CollectionAssert.Contains(received, expected, $"curl's request for {fixture} differs from the recorded one.");
    }

    // ADR-0215 decision 4 (RFC 9458 section 6.2): the relay forwards Host, Content-Type, Content-Length, Connection and
    // Accept: message/ohttp-res, and none of the User-Agent and Accept: */* that curl sent it.
    private static void AssertTheGatewayWasReachedWithOnlyTheRelaysFields(SurlServer gateway, byte[] message)
    {
        var posts = gateway.Exchanges.Select(exchange => Encoding.Latin1.GetString(exchange.Received))
            .Where(received => received.StartsWith("POST /gateway ", StringComparison.Ordinal)).ToList();
        Assert.HasCount(1, posts);
        var head = posts[0][..posts[0].IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        StringAssert.Contains(head, $"Host: 127.0.0.1:{gateway.BoundUrl.Port}");
        StringAssert.Contains(head, "Content-Type: " + RequestMediaType);
        StringAssert.Contains(head, $"Content-Length: {message.Length}");
        StringAssert.Contains(head, "Accept: " + ResponseMediaType);
        Assert.IsFalse(head.Contains("User-Agent", StringComparison.OrdinalIgnoreCase), head);
        Assert.IsFalse(head.Contains("curl", StringComparison.OrdinalIgnoreCase), head);
        Assert.IsFalse(head.Contains("*/*", StringComparison.Ordinal), head);
    }

    private static byte[] ReadFixtureRequest(string fixture, SurlServer server, byte[] body)
    {
        using var stream = typeof(UpstreamCurlOhttpTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var head = recorded[..(recorded.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)];
        head = Regex.Replace(head, @"Host: 127\.0\.0\.1:\d+", $"Host: 127.0.0.1:{server.BoundUrl.Port}");
        head = Regex.Replace(head, @"Content-Length: \d+", $"Content-Length: {body.Length}");

        return [.. Encoding.Latin1.GetBytes(head), .. body];
    }

    private async Task<Answer> ReplayAsync(SurlServer server, byte[] request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", server.BoundUrl.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(request, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);
        var received = new List<byte>();
        var buffer = new byte[4096];
        var expectedLength = int.MaxValue;
        while (received.Count < expectedLength)
        {
            var count = await stream.ReadAsync(buffer, TestContext.CancellationToken);
            if (count == 0)
            {
                break;
            }

            received.AddRange(buffer.AsSpan(0, count));
            expectedLength = ExpectedAnswerLength(Encoding.Latin1.GetString([.. received]));
        }

        return Answer.From([.. received]);
    }

    private static int ExpectedAnswerLength(string answerSoFar)
    {
        var separator = answerSoFar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (separator < 0)
        {
            return int.MaxValue;
        }

        var lengthField = answerSoFar[..separator].Split("\r\n")
            .FirstOrDefault(line => line.StartsWith("Content-Length: ", StringComparison.OrdinalIgnoreCase));

        return lengthField is null ? separator + 4 : separator + 4 + int.Parse(lengthField["Content-Length: ".Length..]);
    }

    private async Task<byte[]> FetchKeysWithCurlAsync(Pair pair, string folder)
    {
        var keysFile = Path.Combine(folder, "keys.bin");
        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "--http1.1", "-o", keysFile, pair.GatewayUrl("gateway"));
        Assert.AreEqual(0, result.ExitCode, result.StandardError);

        return await File.ReadAllBytesAsync(keysFile, TestContext.CancellationToken);
    }

    private async Task<byte[]> GetKeysAsync(Pair pair, string path)
    {
        using var client = new HttpClient();

        return await client.GetByteArrayAsync(pair.GatewayUrl(path), TestContext.CancellationToken);
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "surl-ohttp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        disposables.Add(new FolderRemover(folder));

        return folder;
    }

    // A gateway holding /hello.txt on one instance and a relay to it on another, so the relay's exchange with the gateway is real.
    private async Task<Pair> StartPairAsync()
    {
        var gatewayOptions = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        gatewayOptions.Files["hello.txt"] = HelloFile;
        gatewayOptions.ListenUrls.Add("http://127.0.0.1:0");
        foreach (var argument in new[] { "--ohttp-gateway", "/gateway", "--ohttp-seed", "5" })
        {
            gatewayOptions.AdditionalArguments.Add(argument);
        }

        var gateway = await SurlServer.StartAsync(gatewayOptions, TestContext.CancellationToken);
        var relayOptions = new SurlServerOptions { RecordExchanges = true, AllowAnonymous = true };
        relayOptions.ListenUrls.Add("http://127.0.0.1:0");
        relayOptions.AdditionalArguments.Add("--ohttp-relay");
        relayOptions.AdditionalArguments.Add($"/relay=http://127.0.0.1:{gateway.BoundUrl.Port}/gateway");
        var relay = await SurlServer.StartAsync(relayOptions, TestContext.CancellationToken);

        return new Pair(gateway, relay);
    }

    private sealed record SealedRequest(byte[] Message, HpkeContext Context, byte[] Enc);

    private sealed record Pair(SurlServer Gateway, SurlServer Relay) : IAsyncDisposable
    {
        public string GatewayUrl(string path) => $"http://127.0.0.1:{Gateway.BoundUrl.Port}/{path}";

        public string RelayUrl(string path) => $"http://127.0.0.1:{Relay.BoundUrl.Port}/{path}";

        public async ValueTask DisposeAsync()
        {
            await Relay.DisposeAsync();
            await Gateway.DisposeAsync();
        }
    }

    // RFC 9292 section 3.2: a known-length response is the framing indicator 1, the final status, the field section and the
    // content, each section length-prefixed with a variable-length integer (RFC 9000 section 16).
    private sealed record BinaryHttpAnswer(int Status, byte[] Content)
    {
        public static BinaryHttpAnswer Read(byte[] message)
        {
            Assert.AreEqual(1, message[0], "framing indicator of a known-length response");
            var offset = 1;
            var status = (int)ReadInteger(message, ref offset);
            var fieldsLength = (int)ReadInteger(message, ref offset);
            offset += fieldsLength;
            var contentLength = (int)ReadInteger(message, ref offset);

            return new BinaryHttpAnswer(status, message[offset..(offset + contentLength)]);
        }

        private static long ReadInteger(byte[] message, ref int offset)
        {
            var length = 1 << (message[offset] >> 6);
            long value = message[offset] & 0x3F;
            for (var index = 1; index < length; index++)
            {
                value = (value << 8) | message[offset + index];
            }

            offset += length;

            return value;
        }
    }

    private sealed record Answer(string[] Head, byte[] Body)
    {
        public string Text => string.Join("\r\n", Head);

        public int Status => int.Parse(Head[0].Split(' ')[1]);

        public static Answer From(byte[] output)
        {
            var text = Encoding.Latin1.GetString(output);
            var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, separator, text);

            return new Answer(text[..separator].Split("\r\n"), output[(separator + 4)..]);
        }
    }

    private sealed class FolderRemover(string folder) : IDisposable
    {
        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
