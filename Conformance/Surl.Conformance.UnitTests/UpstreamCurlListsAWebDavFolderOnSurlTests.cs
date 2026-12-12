using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build lists a folder on a live, in-process <c>surl --webdav</c> (ADR-0213; BL-2656).
/// Upstream curl 8.21.0 has no WebDAV option, so each request is made with generic options: <c>-X PROPFIND</c>, <c>-H</c>
/// and <c>--data</c>. The four <c>PROPFIND</c> cases are <c>Depth: 0</c> and <c>Depth: 1</c>, each with no body and with an
/// <c>allprop</c> body; each checks curl's exit code (0), the <c>207</c> and its XML content type, and, as RFC 4918
/// section 9.1 says, the <c>href</c> and <c>resourcetype</c> of every listed member: the folder and a subfolder are
/// <c>collection</c>, the file is empty. A request with no <c>Depth</c> is taken as <c>infinity</c> and is <c>403</c> with
/// the <c>propfind-finite-depth</c> precondition (section 9.1), and <c>-X OPTIONS</c> shows <c>DAV: 1</c> and the read-only
/// <c>Allow</c> (section 10.1). The requests curl sends were recorded with <c>Record-CurlExchange.ps1</c> on 2026-12-11
/// (Fixtures/README.md) and are replayed byte for byte, with the <c>Host</c> field replaced, to show that <c>surl</c>
/// answers the recorded bytes as the live runs show. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlListsAWebDavFolderOnSurlTests
{
    private static readonly XNamespace Dav = "DAV:";

    private static readonly byte[] ServedFile = "listed by PROPFIND\n"u8.ToArray();

    private const string AllPropBody = "<?xml version=\"1.0\" encoding=\"utf-8\"?><propfind xmlns=\"DAV:\"><allprop/></propfind>";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PropfindOfDepthZeroWithNoBody_ExitsZeroWithTheFolderAloneAsMultistatus()
    {
        await using var surl = await StartAsync();

        var answer = await PropfindWithCurlAsync(surl, "0");

        AssertMultistatus(answer);
        CollectionAssert.AreEqual(new[] { "/" }, answer.Members.Select(member => member.Href).ToArray());
        Assert.IsTrue(answer.Members[0].IsCollection);
    }

    [TestMethod]
    public async Task PropfindOfDepthOneWithNoBody_ExitsZeroWithTheFolderAndItsMembersAsMultistatus()
    {
        await using var surl = await StartAsync();

        var answer = await PropfindWithCurlAsync(surl, "1");

        AssertMultistatus(answer);
        AssertFolderAndItsMembers(answer);
    }

    [TestMethod]
    public async Task PropfindOfDepthZeroWithAnAllPropBody_ExitsZeroWithTheFolderAloneAsMultistatus()
    {
        await using var surl = await StartAsync();

        var answer = await PropfindWithCurlAsync(surl, "0", "--data", AllPropBody, "-H", "Content-Type: application/xml");

        AssertMultistatus(answer);
        CollectionAssert.AreEqual(new[] { "/" }, answer.Members.Select(member => member.Href).ToArray());
        Assert.IsTrue(answer.Members[0].IsCollection);
    }

    [TestMethod]
    public async Task PropfindOfDepthOneWithAnAllPropBody_ExitsZeroWithTheFolderAndItsMembersAsMultistatus()
    {
        await using var surl = await StartAsync();

        var answer = await PropfindWithCurlAsync(surl, "1", "--data", AllPropBody, "-H", "Content-Type: application/xml");

        AssertMultistatus(answer);
        AssertFolderAndItsMembers(answer);
    }

    [TestMethod]
    public async Task PropfindWithNoDepthField_ExitsZeroWithForbiddenAndTheFiniteDepthPrecondition()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-i", "-X", "PROPFIND", surl.UrlOf(""));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var answer = SplitAnswer(result.StandardOutput);
        StringAssert.StartsWith(answer.Head[0], "HTTP/1.1 403");
        var error = XDocument.Parse(answer.Body).Root!;
        Assert.AreEqual(Dav + "error", error.Name);
        Assert.IsNotNull(error.Element(Dav + "propfind-finite-depth"), answer.Body);
    }

    [TestMethod]
    public async Task OptionsRequest_ExitsZeroWithDavClassOneAndTheReadOnlyAllow()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-i", "-X", "OPTIONS", surl.UrlOf(""));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var answer = SplitAnswer(result.StandardOutput);
        StringAssert.StartsWith(answer.Head[0], "HTTP/1.1 200");
        Assert.AreEqual("1", FieldOf(answer.Head, "DAV"));
        Assert.AreEqual("OPTIONS, GET, HEAD, PROPFIND", FieldOf(answer.Head, "Allow"));
        Assert.AreEqual(string.Empty, answer.Body);
    }

    [TestMethod]
    [DataRow("webdav-propfind-depth0-empty", "207", 1)]
    [DataRow("webdav-propfind-depth1-empty", "207", 3)]
    [DataRow("webdav-propfind-depth0-allprop", "207", 1)]
    [DataRow("webdav-propfind-depth1-allprop", "207", 3)]
    [DataRow("webdav-propfind-no-depth", "403", 0)]
    [DataRow("webdav-options", "200", 0)]
    public async Task RecordedRequest_IsAnsweredAsTheLiveCurlRunShows(string fixture, string status, int listedMembers)
    {
        await using var surl = await StartAsync();

        var answer = await ReplayAsync(surl, ReadFixtureRequest(fixture, surl));

        StringAssert.StartsWith(answer, $"HTTP/1.1 {status}");
        Assert.AreEqual(listedMembers, answer.Split("<D:href>").Length - 1, answer);
    }

    private async Task<PropfindAnswer> PropfindWithCurlAsync(SurlOnLoopback surl, string depth, params string[] extraArguments)
    {
        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, ["-sS", "-i", "-X", "PROPFIND", "-H", $"Depth: {depth}", .. extraArguments, surl.UrlOf("")]);

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var (head, body) = SplitAnswer(result.StandardOutput);
        StringAssert.StartsWith(head[0], "HTTP/1.1 207");
        var multistatus = XDocument.Parse(body).Root!;
        Assert.AreEqual(Dav + "multistatus", multistatus.Name);

        return new PropfindAnswer(head, [.. multistatus.Elements(Dav + "response").Select(ReadMember)]);
    }

    private static void AssertMultistatus(PropfindAnswer answer) =>
        StringAssert.StartsWith(FieldOf(answer.Head, "Content-Type"), "application/xml");

    private static void AssertFolderAndItsMembers(PropfindAnswer answer)
    {
        var byHref = answer.Members.ToDictionary(member => member.Href);
        CollectionAssert.AreEquivalent(new[] { "/", "/a.txt", "/sub/" }, byHref.Keys.ToArray());
        Assert.IsTrue(byHref["/"].IsCollection);
        Assert.IsTrue(byHref["/sub/"].IsCollection);
        Assert.IsFalse(byHref["/a.txt"].IsCollection);
    }

    private static PropfindMember ReadMember(XElement response)
    {
        var resourceType = response.Descendants(Dav + "resourcetype").First();

        return new PropfindMember(
            response.Element(Dav + "href")!.Value, resourceType.Element(Dav + "collection") is not null);
    }

    private static (string[] Head, string Body) SplitAnswer(byte[] output)
    {
        var text = Encoding.UTF8.GetString(output);
        var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, separator, text);

        return (text[..separator].Split("\r\n"), text[(separator + 4)..]);
    }

    private static string FieldOf(string[] head, string name) =>
        head.Single(line => line.StartsWith($"{name}: ", StringComparison.OrdinalIgnoreCase))[(name.Length + 2)..];

    private Task<SurlOnLoopback> StartAsync() =>
        SurlOnLoopback.StartAsync(
            "http",
            new Dictionary<string, byte[]> { ["a.txt"] = ServedFile },
            ["sub"],
            ["--allow-anonymous", "--webdav"],
            TestContext.CancellationToken);

    private static string ReadFixtureRequest(string fixture, SurlOnLoopback surl)
    {
        using var stream = typeof(UpstreamCurlListsAWebDavFolderOnSurlTests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/request.bin")
            ?? throw new InvalidOperationException($"Fixture {fixture} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);
        var recorded = reader.ReadToEnd();
        var recordedHost = recorded.Split("\r\n").Single(line => line.StartsWith("Host: ", StringComparison.Ordinal));

        return recorded.Replace(recordedHost, $"Host: 127.0.0.1:{surl.BaseUrl.Port}");
    }

    private async Task<string> ReplayAsync(SurlOnLoopback surl, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", surl.BaseUrl.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes(request), TestContext.CancellationToken);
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

        return Encoding.UTF8.GetString([.. received]);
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

    private sealed record PropfindMember(string Href, bool IsCollection);

    private sealed record PropfindAnswer(string[] Head, IReadOnlyList<PropfindMember> Members);
}
