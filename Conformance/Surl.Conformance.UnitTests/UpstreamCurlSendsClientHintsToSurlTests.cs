using System.Text;

namespace Surl.Conformance;

/// <summary>
/// Pinned upstream curl 8.21.0 sends client hints to a live, in-process <c>surl --accept-ch --critical-ch --vary</c>
/// (ADR-0226; BL-2777). The pinned build has no client-hint option, reads no <c>Accept-CH</c> and never retries on
/// <c>Critical-CH</c>, so a hint is sent with <c>-H</c> (RFC 8942 section 2) and the answer's <c>Accept-CH</c>, <c>Critical-CH</c>
/// and <c>Vary</c> fields are read from <c>-D</c>. The rule is: no hint, the path's own file (the fallback); a matching hint,
/// the rule's file with <c>Vary</c> naming the field (RFC 8942 section 2.2, RFC 9110 section 12.5.5). Inconclusive where no
/// pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlSendsClientHintsToSurlTests
{
    private const string FallbackBody = "fallback page for every browser\n";
    private const string MobileBody = "mobile page for small screens\n";

    private static readonly string[] Options =
    [
        "--accept-ch", "/page.html=Sec-CH-UA-Mobile",
        "--vary", "/page.html=Sec-CH-UA-Mobile:?1=mobile.html",
    ];

    private readonly List<string> files = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteFiles()
    {
        foreach (var file in files)
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public async Task PlainGet_CurlExitsZeroAndGetsTheFallbackFileWithAcceptChAndVary()
    {
        var run = await RunAsync(Options);

        Assert.AreEqual(0, run.ExitCode, run.Diagnosis);
        Assert.AreEqual("200", run.Status);
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Accept-CH"));
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Vary"));
        Assert.AreEqual("", run.Header("Critical-CH"));
        Assert.AreEqual(FallbackBody, run.Body);
    }

    [TestMethod]
    public async Task GetWithTheMobileHint_CurlExitsZeroAndGetsTheMobileFileWithVary()
    {
        var run = await RunAsync(Options, "-H", "Sec-CH-UA-Mobile: ?1");

        Assert.AreEqual(0, run.ExitCode, run.Diagnosis);
        Assert.AreEqual("200", run.Status);
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Vary"));
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Accept-CH"));
        Assert.AreEqual(MobileBody, run.Body);
    }

    [TestMethod]
    public async Task GetWithAnotherValueOfTheHint_CurlGetsTheFallbackFileWithVary()
    {
        var run = await RunAsync(Options, "-H", "Sec-CH-UA-Mobile: ?0");

        Assert.AreEqual(0, run.ExitCode, run.Diagnosis);
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Vary"));
        Assert.AreEqual(FallbackBody, run.Body);
    }

    [TestMethod]
    public async Task CriticalChOnTheAnswer_CurlDoesNotRetryAndExitsZero()
    {
        string[] options = [.. Options, "--critical-ch", "/page.html=Sec-CH-UA-Mobile"];

        var run = await RunAsync(options);

        Assert.AreEqual(0, run.ExitCode, run.Diagnosis);
        Assert.AreEqual("200", run.Status);
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Accept-CH"));
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Critical-CH"));
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Vary"));
        Assert.AreEqual(FallbackBody, run.Body);
        Assert.AreEqual(1, run.ResponseCount, "curl must not retry on Critical-CH: " + run.Head);
    }

    [TestMethod]
    public async Task CriticalChOnTheAnswer_WithTheMobileHint_CurlGetsTheMobileFileOnTheFirstRequest()
    {
        string[] options = [.. Options, "--critical-ch", "/page.html=Sec-CH-UA-Mobile"];

        var run = await RunAsync(options, "-H", "Sec-CH-UA-Mobile: ?1");

        Assert.AreEqual(0, run.ExitCode, run.Diagnosis);
        Assert.AreEqual("Sec-CH-UA-Mobile", run.Header("Critical-CH"));
        Assert.AreEqual(MobileBody, run.Body);
        Assert.AreEqual(1, run.ResponseCount, run.Head);
    }

    private async Task<Run> RunAsync(string[] surlOptions, params string[] curlExtra)
    {
        var data = Directory.CreateTempSubdirectory("surl-client-hints-");
        var head = Path.Combine(Path.GetTempPath(), "surl-ch-head-" + Guid.NewGuid().ToString("N") + ".txt");
        var body = Path.Combine(Path.GetTempPath(), "surl-ch-body-" + Guid.NewGuid().ToString("N") + ".bin");
        files.Add(head);
        files.Add(body);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(data.FullName, "page.html"), FallbackBody, TestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(data.FullName, "mobile.html"), MobileBody, TestContext.CancellationToken);
            await using var surl = await SurlOnLoopback.StartOverDirectoryAsync(
                "http", data.FullName, surlOptions, TestContext.CancellationToken);

            var result = await PinnedUpstreamCurl.RunAsync(
                TestContext, ["-sS", "-D", head, "-o", body, .. curlExtra, surl.UrlOf("page.html")]);

            var headText = File.Exists(head) ? await File.ReadAllTextAsync(head, Encoding.Latin1, TestContext.CancellationToken) : "";
            var bodyText = File.Exists(body) ? await File.ReadAllTextAsync(body, Encoding.Latin1, TestContext.CancellationToken) : "";

            return new Run(result.ExitCode ?? -1, headText, bodyText, result.StandardError + surl.Log);
        }
        finally
        {
            data.Delete(recursive: true);
        }
    }

    private sealed record Run(int ExitCode, string Head, string Body, string Diagnosis)
    {
        public int ResponseCount => Head.Split("\r\n").Count(line => line.StartsWith("HTTP/", StringComparison.Ordinal));

        public string Status => Head.Split(' ', 3)[1];

        public string Header(string name)
        {
            var line = Head.Split("\r\n").FirstOrDefault(candidate => candidate.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));

            return line is null ? "" : line[(name.Length + 1)..].Trim();
        }
    }
}
