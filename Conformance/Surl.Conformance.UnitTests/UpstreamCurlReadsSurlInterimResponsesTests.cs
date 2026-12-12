using System.Text;

namespace Surl.Conformance;

/// <summary>
/// Pinned upstream curl 8.21.0 completes <c>GET</c> exchanges against a live, in-process <c>surl</c> whose scripted
/// route sends interim (1xx) responses before its final <c>200</c>, over HTTP/1.1, HTTP/2 and HTTP/3 (BL-2829;
/// RFC 9110 section 15.2, RFC 9113 section 8.1, RFC 9114 section 4.1). The route is seeded with
/// <c>--seed routes:add_route;...;interim=</c>. With <c>-i</c> curl prints every head it reads, so its output starts
/// with the interim heads in order, then the final head and the body. HTTP/1.1 runs the reference build; HTTP/2 and
/// HTTP/3 run the static 8.21.0 build on Windows (the reference build has no HTTP2 or HTTP3 there) and the
/// reference build elsewhere. Inconclusive where the build is absent.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlReadsSurlInterimResponsesTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0 (ADR-0081 decision 1, ADR-0082 decision 1).
    private const string StaticWindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    private const string Seed104 = "104%0AUpload-Draft-Interop-Version: 6";

    private const string Seed103 = "103%0ALink: </style.css>%3B rel%3Dpreload";

    private const string Seed103Then104 = Seed103 + "%0A%0A" + Seed104;

    private const string WriteOut = "|%{http_version}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetOverHttp11_After104_PrintsTheInterimHeadThenTheFinalAnswer() =>
        await AssertHttp11Async(Seed104, "HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\n");

    [TestMethod]
    public async Task GetOverHttp11_After103Then104_PrintsBothInterimHeadsInOrderThenTheFinalAnswer() =>
        await AssertHttp11Async(
            Seed103Then104,
            "HTTP/1.1 103 Early Hints\r\nLink: </style.css>; rel=preload\r\n\r\n"
            + "HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\n");

    [TestMethod]
    public async Task GetOverHttp2_After104_PrintsTheInterimHeadThenTheFinalAnswer() =>
        await AssertHttp2Async(Seed104, "HTTP/2 104 \r\nupload-draft-interop-version: 6\r\n\r\n");

    [TestMethod]
    public async Task GetOverHttp2_After103Then104_PrintsBothInterimHeadsInOrderThenTheFinalAnswer() =>
        await AssertHttp2Async(
            Seed103Then104,
            "HTTP/2 103 \r\nlink: </style.css>; rel=preload\r\n\r\nHTTP/2 104 \r\nupload-draft-interop-version: 6\r\n\r\n");

    [TestMethod]
    public async Task GetOverHttp3_After104_PrintsTheInterimHeadThenTheFinalAnswer() =>
        await AssertHttp3Async(Seed104, "HTTP/3 104 \r\nupload-draft-interop-version: 6\r\n\r\n");

    [TestMethod]
    public async Task GetOverHttp3_After103Then104_PrintsBothInterimHeadsInOrderThenTheFinalAnswer() =>
        await AssertHttp3Async(
            Seed103Then104,
            "HTTP/3 103 \r\nlink: </style.css>; rel=preload\r\n\r\nHTTP/3 104 \r\nupload-draft-interop-version: 6\r\n\r\n");

    private async Task AssertHttp11Async(string interim, string expectedInterimHeads)
    {
        await using var surl = await StartAsync("http", interim);

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-i", "-w", WriteOut, surl.UrlOf("p"));

        AssertCompleted(result, expectedInterimHeads, "HTTP/1.1 200 OK\r\n", "1.1");
    }

    private async Task AssertHttp2Async(string interim, string expectedInterimHeads)
    {
        await using var surl = await StartAsync("http", interim);

        var result = await RunStaticOrReferenceAsync("-sS", "-i", "--http2-prior-knowledge", "-w", WriteOut, surl.UrlOf("p"));

        AssertCompleted(result, expectedInterimHeads, "HTTP/2 200 \r\n", "2");
    }

    private async Task AssertHttp3Async(string interim, string expectedInterimHeads)
    {
        await using var surl = await StartAsync("https", interim, "--self-signed", "--http3");

        var result = await RunStaticOrReferenceAsync("-sS", "-i", "-k", "--http3-only", "-w", WriteOut, surl.UrlOf("p"));

        AssertCompleted(result, expectedInterimHeads, "HTTP/3 200 \r\n", "3");
    }

    private void AssertCompleted(UpstreamCurlRunResult result, string interimHeads, string finalStatusLine, string httpVersion)
    {
        var output = Encoding.Latin1.GetString(result.StandardOutput);
        TestContext.WriteLine($"exit {result.ExitCode}; stderr: {result.StandardError}\n{output}");

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual(string.Empty, result.StandardError);
        StringAssert.StartsWith(output, interimHeads + finalStatusLine);
        StringAssert.EndsWith(output, "\r\n\r\nhello" + "|" + httpVersion);
    }

    private Task<SurlOnLoopback> StartAsync(string scheme, string interim, params string[] options) =>
        SurlOnLoopback.StartAsync(
            scheme,
            new Dictionary<string, byte[]>(),
            [],
            [.. options, "--seed", $"routes:add_route;method=GET;path=/p;status=200;body=hello;interim={interim}"],
            TestContext.CancellationToken);

    private Task<UpstreamCurlRunResult> RunStaticOrReferenceAsync(params string[] arguments) =>
        OperatingSystem.IsWindows()
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, StaticWindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);
}
