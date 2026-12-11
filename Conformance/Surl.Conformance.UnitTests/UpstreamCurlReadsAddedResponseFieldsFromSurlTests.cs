using System.Security.Cryptography;
using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build reads the response fields <c>surl --add-header</c> adds (ADR-0209; BL-2621) from a
/// live, in-process <c>surl</c>: <c>-D</c> dumps and <c>-i</c> output show each added field exactly once, on a served
/// file, on a scripted route (after the route's own field) and on a <c>404</c> refusal, over HTTP/1.1 and over HTTP/2
/// by prior knowledge. Each case checks curl's exit code (0), that the dump holds each added field exactly once, and the
/// body byte for byte. HTTP/1.1 runs the reference build; HTTP/2 runs the build ADR-0081 names on Windows and the
/// reference build elsewhere. HTTP/2 writes field names in lower case. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlReadsAddedResponseFieldsFromSurlTests
{
    // stunnel/static-curl's build of upstream curl's tag 8.21.0: the Windows build HTTP/2 is
    // measured with (ADR-0081, decision 1).
    private const string Http2WindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

    private const string CacheStatus = "surl; hit";

    private static readonly byte[] ServedFile = "added fields on a served file\n"u8.ToArray();

    private static readonly string Digest = $"sha-256=:{Convert.ToBase64String(SHA256.HashData(ServedFile))}:";

    private static readonly string[] AddHeaderOptions =
    [
        "--add-header", $"*=Cache-Status: {CacheStatus}",
        "--add-header", $"/a.txt=Repr-Digest: {Digest}",
    ];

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
    public async Task DumpOfAServedFileOverHttp11_HoldsEachAddedFieldOnce()
    {
        await using var surl = await StartAsync();
        var dump = NewDumpPath();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-D", dump, "-w", "%{http_version}", surl.UrlOf("a.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(ServedFile.Concat("1.1"u8.ToArray()).ToArray(), result.StandardOutput);
        var lines = await ReadDumpLinesAsync(dump);
        Assert.AreEqual("HTTP/1.1 200 OK", lines[0]);
        AssertOnce(lines, $"Cache-Status: {CacheStatus}");
        AssertOnce(lines, $"Repr-Digest: {Digest}");
    }

    [TestMethod]
    public async Task IncludeOfAServedFileOverHttp11_ShowsEachAddedFieldOnceBeforeTheBody()
    {
        await using var surl = await StartAsync();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-i", surl.UrlOf("a.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        var output = Encoding.UTF8.GetString(result.StandardOutput);
        var separator = output.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, separator, output);
        var lines = output[..separator].Split("\r\n");
        Assert.AreEqual("HTTP/1.1 200 OK", lines[0]);
        AssertOnce(lines, $"Cache-Status: {CacheStatus}");
        AssertOnce(lines, $"Repr-Digest: {Digest}");
        Assert.AreEqual(Encoding.UTF8.GetString(ServedFile), output[(separator + 4)..]);
    }

    [TestMethod]
    public async Task DumpOfAServedFileOverHttp2_HoldsEachAddedFieldOnceInLowerCase()
    {
        await using var surl = await StartAsync();
        var dump = NewDumpPath();

        var result = await RunHttp2CurlAsync("-sS", "--http2-prior-knowledge", "-D", dump, "-w", "%{http_version}", surl.UrlOf("a.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(ServedFile.Concat("2"u8.ToArray()).ToArray(), result.StandardOutput);
        var lines = await ReadDumpLinesAsync(dump);
        StringAssert.StartsWith(lines[0], "HTTP/2 200");
        AssertOnce(lines, $"cache-status: {CacheStatus}");
        AssertOnce(lines, $"repr-digest: {Digest}");
    }

    [TestMethod]
    public async Task DumpOfAScriptedRouteOverHttp11_HoldsTheRouteFieldThenTheAddedField()
    {
        await using var surl = await StartAsync(
            "--seed", "routes:add_route;method=GET;path=/r;status=200;content_type=text/plain;body=routed;headers=X-Route: one");
        var dump = NewDumpPath();

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-D", dump, surl.UrlOf("r"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("routed", Encoding.UTF8.GetString(result.StandardOutput));
        var lines = await ReadDumpLinesAsync(dump);
        AssertOnce(lines, "X-Route: one");
        AssertOnce(lines, $"Cache-Status: {CacheStatus}");
        Assert.IsLessThan(Array.IndexOf(lines, $"Cache-Status: {CacheStatus}"), Array.IndexOf(lines, "X-Route: one"));
        AssertAbsent(lines, "Repr-Digest:");
    }

    [TestMethod]
    public async Task DumpOfAMissingFileOverHttp11_HoldsTheStarFieldOnTheNotFoundAnswerAndNotThePathField()
    {
        await using var surl = await StartAsync();
        var dump = NewDumpPath();

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-D", dump, "-o", NewDumpPath(), "-w", "%{http_code}", surl.UrlOf("missing.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("404", Encoding.UTF8.GetString(result.StandardOutput));
        var lines = await ReadDumpLinesAsync(dump);
        StringAssert.StartsWith(lines[0], "HTTP/1.1 404");
        AssertOnce(lines, $"Cache-Status: {CacheStatus}");
        AssertAbsent(lines, "Repr-Digest:");
    }

    [TestMethod]
    public async Task DumpOfAMissingFileOverHttp2_HoldsTheStarFieldOnTheNotFoundAnswer()
    {
        await using var surl = await StartAsync();
        var dump = NewDumpPath();

        var result = await RunHttp2CurlAsync(
            "-sS", "--http2-prior-knowledge", "-D", dump, "-o", NewDumpPath(), "-w", "%{http_code}", surl.UrlOf("missing.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        Assert.AreEqual("404", Encoding.UTF8.GetString(result.StandardOutput));
        var lines = await ReadDumpLinesAsync(dump);
        StringAssert.StartsWith(lines[0], "HTTP/2 404");
        AssertOnce(lines, $"cache-status: {CacheStatus}");
        AssertAbsent(lines, "repr-digest:");
    }

    private static void AssertOnce(string[] lines, string field) =>
        Assert.AreEqual(1, lines.Count(line => line == field), $"{field} in: {string.Join(" | ", lines)}");

    private static void AssertAbsent(string[] lines, string fieldNamePrefix) =>
        Assert.IsFalse(
            lines.Any(line => line.StartsWith(fieldNamePrefix, StringComparison.Ordinal)),
            $"{fieldNamePrefix} in: {string.Join(" | ", lines)}");

    private string NewDumpPath()
    {
        var directory = Directory.CreateTempSubdirectory("surl-conformance-added-fields-").FullName;
        temporaryDirectories.Add(directory);
        return Path.Combine(directory, "dump.txt");
    }

    private async Task<string[]> ReadDumpLinesAsync(string dump) =>
        (await File.ReadAllTextAsync(dump, TestContext.CancellationToken))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private Task<SurlOnLoopback> StartAsync(params string[] extraOptions) =>
        SurlOnLoopback.StartAsync(
            "http",
            new Dictionary<string, byte[]> { ["a.txt"] = ServedFile },
            [],
            ["--allow-anonymous", .. AddHeaderOptions, .. extraOptions],
            TestContext.CancellationToken);

    private Task<UpstreamCurlRunResult> RunHttp2CurlAsync(params string[] arguments) =>
        OperatingSystem.IsWindows()
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, Http2WindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);
}
