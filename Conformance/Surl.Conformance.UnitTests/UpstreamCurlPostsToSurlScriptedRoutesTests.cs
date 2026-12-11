using System.Text;
using System.Text.Json;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build POSTs to a live, in-process <c>surl</c> whose <c>routes</c> store scripts the answer
/// (ADR-0201 and its 2026-12-11 amendment; BL-2615): a GraphQL JSON POST (<c>--json</c>), a Connect binary POST
/// (<c>--data-binary</c>, <c>-H</c>) answered with a <c>body_base64</c> route, and an OTLP-shaped
/// <c>POST /v1/traces</c>. Each case checks curl's exit code (0), the status and the answered body byte for byte, then
/// reads the request back through the control endpoint's <c>read_requests</c> and compares it with what curl 8.21.0 sent
/// to a canned loopback server, measured on 2026-12-11 with <c>Record-CurlExchange.ps1</c>: the request-line, the
/// <c>Content-Type</c>, <c>Accept</c> and <c>Content-Length</c> fields and the body bytes. <c>--json</c> sends
/// <c>Content-Type: application/json</c> and <c>Accept: application/json</c>; <c>--data-binary</c> sends curl's
/// <c>Accept: */*</c>. Curl answered 0 on all three recordings. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlPostsToSurlScriptedRoutesTests
{
    private const string Token = "scripted-routes-token-0123456789abcdef";

    // The Connect answer: flag 0, length 6, then bytes that are not UTF-8 (FF FE 80), a NUL, DEL, LF and CR.
    private static readonly byte[] ConnectAnswer = [0, 0, 0, 0, 6, 0xFF, 0xFE, 0x80, 0, 0x7F, 0x0A, 0x0D];

    // The Connect call: flag 0, length 5, "hello" (valid UTF-8, so read_requests holds it as text).
    private static readonly byte[] ConnectCall = [0, 0, 0, 0, 5, 0x68, 0x65, 0x6C, 0x6C, 0x6F];

    private const string GraphQlQuery = "{\"query\":\"{a}\"}";

    private const string GraphQlAnswer = "{\"data\":{\"a\":1}}";

    private const string Span = "{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{\"name\":\"s\"}]}]}]}";

    private readonly List<string> temporaryDirectories = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteTemporaryDirectories()
    {
        foreach (var directory in temporaryDirectories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task JsonPostToAGraphQlRoute_ExitsZeroWithTheScriptedStatusAndBody()
    {
        await using var surl = await StartAsync(
            $"routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body={GraphQlAnswer}");

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-s", "-w", "%{http_code}", "--json", GraphQlQuery, surl.UrlOf("graphql"));
        var request = await ReadSingleRequestAsync(surl);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual(GraphQlAnswer + "200", Encoding.UTF8.GetString(result.StandardOutput));
        AssertRequest(request, "/graphql", "application/json", "Accept: application/json", GraphQlQuery);
    }

    [TestMethod]
    public async Task BinaryPostToAConnectRoute_ExitsZeroAndWritesTheSeededBytes()
    {
        await using var surl = await StartAsync(
            $"routes:add_route;method=POST;path=/svc.Method/Call;status=200;content_type=application/connect+proto;body_base64={Uri.EscapeDataString(Convert.ToBase64String(ConnectAnswer))}");
        var directory = NewTemporaryDirectory();
        var callFile = Path.Combine(directory, "call.bin");
        var answerFile = Path.Combine(directory, "out.bin");
        await File.WriteAllBytesAsync(callFile, ConnectCall, TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-s", "-w", "%{http_code}", "--data-binary", $"@{callFile}",
            "-H", "Content-Type: application/connect+proto", "-o", answerFile, surl.UrlOf("svc.Method/Call"));
        var request = await ReadSingleRequestAsync(surl);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("200", Encoding.UTF8.GetString(result.StandardOutput));
        CollectionAssert.AreEqual(ConnectAnswer, await File.ReadAllBytesAsync(answerFile, TestContext.CancellationToken));
        AssertRequest(request, "/svc.Method/Call", "application/connect+proto", "Accept: */*", Encoding.UTF8.GetString(ConnectCall));
    }

    [TestMethod]
    public async Task JsonPostFromAFileToAnOtlpTracesRoute_ExitsZeroWithTheScriptedStatusAndNoBody()
    {
        await using var surl = await StartAsync("routes:add_route;method=POST;path=/v1/traces;status=200");
        var spanFile = Path.Combine(NewTemporaryDirectory(), "span.json");
        await File.WriteAllTextAsync(spanFile, Span, TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-s", "-w", "%{http_code}", "--json", $"@{spanFile}", surl.UrlOf("v1/traces"));
        var request = await ReadSingleRequestAsync(surl);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("200", Encoding.UTF8.GetString(result.StandardOutput));
        AssertRequest(request, "/v1/traces", "application/json", "Accept: application/json", Span);
    }

    private static void AssertRequest(JsonElement request, string target, string contentType, string accept, string body)
    {
        var headers = request.GetProperty("headers").GetString()!.Split('\n');

        Assert.AreEqual("POST", request.GetProperty("method").GetString());
        Assert.AreEqual(target, request.GetProperty("target").GetString());
        CollectionAssert.Contains(headers, $"Content-Type: {contentType}");
        CollectionAssert.Contains(headers, accept);
        CollectionAssert.Contains(headers, $"Content-Length: {Encoding.UTF8.GetByteCount(body)}");
        Assert.AreEqual(body, request.GetProperty("body").GetString());
        Assert.IsFalse(request.GetProperty("body_truncated").GetBoolean());
    }

    private string NewTemporaryDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("surl-conformance-routes-").FullName;
        temporaryDirectories.Add(directory);
        return directory;
    }

    private async Task<SurlOnLoopback> StartAsync(string seed)
    {
        var tokenFile = Path.Combine(NewTemporaryDirectory(), "control.token");
        await File.WriteAllTextAsync(tokenFile, Token + "\n", TestContext.CancellationToken);

        return await SurlOnLoopback.StartInMemoryWithControlAsync(
            ["http"], ["--allow-anonymous", "--seed", seed], tokenFile, TestContext.CancellationToken);
    }

    private async Task<JsonElement> ReadSingleRequestAsync(SurlOnLoopback surl)
    {
        var read = await PinnedUpstreamCurl.RunAsync(
            TestContext,
            "-sS", "--fail-with-body", "-X", "POST", "-H", $"Authorization: Bearer {Token}",
            $"{surl.ControlUrl!.AbsoluteUri.TrimEnd('/')}/v1/stores/routes/operations/read_requests");
        Assert.AreEqual(0, read.ExitCode, read.StandardError);

        using var document = JsonDocument.Parse(read.StandardOutput);
        var requests = document.RootElement.GetProperty("result").GetProperty("requests");
        Assert.AreEqual(1, requests.GetArrayLength(), Encoding.UTF8.GetString(read.StandardOutput));

        return requests[0].Clone();
    }
}
