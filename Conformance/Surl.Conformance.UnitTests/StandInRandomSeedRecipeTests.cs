using System.Text;
using System.Text.RegularExpressions;
using Surl.Api;

namespace Surl.Conformance;

/// <summary>
/// Recipe: two runs of a test get the same answers from two servers given one <see cref="SurlServerOptions.RandomSeed"/>
/// (BL-3067, FR-064), over <c>http</c> (the URL of a new resumable upload), <c>s3</c> (the request id) and <c>rtsp</c>
/// (the session id), while a login challenge's nonce is new every time. The pinned upstream curl makes the HTTP and S3
/// requests; its tool sends no RTSP <c>SETUP</c>, so those bytes are written from RFC 2326. Inconclusive where no pinned
/// build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInRandomSeedRecipeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task TwoRunsWithOneSeed_AnswerTheSameIdentifiersOverEachProtocol()
    {
        var first = await RunAsync(seed: 42);
        var second = await RunAsync(seed: 42);
        var other = await RunAsync(seed: 43);

        CollectionAssert.AreEqual(first.Identifiers, second.Identifiers);
        for (var index = 0; index < first.Identifiers.Length; index++)
        {
            Assert.AreNotEqual(first.Identifiers[index], other.Identifiers[index], $"identifier {index} follows the seed");
        }

        Assert.AreNotEqual(first.Nonce, second.Nonce, "a nonce never follows the seed");
    }

    private async Task<(string[] Identifiers, string Nonce)> RunAsync(long seed)
    {
        var options = new SurlServerOptions
        {
            RandomSeed = seed,
            AreExtensionsTurnedOn = true,
            AllowAnonymous = true,
            AllowUploads = true,
            ResumableUploads = true,
            SelfSigned = true,
        };
        foreach (var scheme in new[] { "http", "s3", "rtsp" })
        {
            options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        }

        options.Files["bucket/key.txt"] = "object\n"u8.ToArray();
        options.Files["clip.bin"] = "clip"u8.ToArray();
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        var upload = await HeadersOfAsync(
            server, "http", "/upload.bin", "-X", "POST", "-H", "Tus-Resumable: 1.0.0", "-H", "Upload-Length: 5");
        var stored = await HeadersOfAsync(server, "s3", "/bucket/key.txt", "-k");
        var session = await SetUpRtspAsync(server);

        return ([Match(upload, "Location: (.+)"), Match(stored, "x-amz-request-id: (.+)"), session], await ReadNonceAsync());
    }

    // The nonce of a Digest challenge from a server with an account, seeded as the other two are.
    private async Task<string> ReadNonceAsync()
    {
        var options = new SurlServerOptions { RandomSeed = 42 };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Accounts.Add(new SurlAccount("alice", "secret"));
        options.AuthenticationMethods = ["digest"];
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);

        return Match(await HeadersOfAsync(server, "http", "/hello.txt"), "nonce=\"([^\"]+)\"");
    }

    private async Task<string> HeadersOfAsync(SurlServer server, string scheme, string path, params string[] arguments)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == scheme);
        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, ["-sS", "-i", "-m", "30", .. arguments, $"{(scheme == "s3" ? "https" : scheme)}://{url.Host}:{url.Port}{path}"]);
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        return Encoding.Latin1.GetString(result.StandardOutput);
    }

    private async Task<string> SetUpRtspAsync(SurlServer server)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == "rtsp");
        using var client = await StandInLoopbackClient.ConnectAsync(url, TestContext.CancellationToken);
        var stream = client.GetStream();
        var request = $"SETUP rtsp://{url.Host}:{url.Port}/clip.bin RTSP/1.0\r\nCSeq: 1\r\n"
            + "Transport: RTP/AVP/TCP;unicast;interleaved=0-1\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), TestContext.CancellationToken);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var head = new StringBuilder();
        while (await reader.ReadLineAsync(TestContext.CancellationToken) is { Length: > 0 } line)
        {
            head.Append(line).Append("\r\n");
        }

        return Match(head.ToString(), "Session: ([^;\r]+)");
    }

    private static string Match(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        Assert.IsTrue(match.Success, $"{pattern} is not in: {text}");
        return match.Groups[1].Value.TrimEnd('\r');
    }
}
