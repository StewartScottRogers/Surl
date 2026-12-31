using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build sends a PROXY protocol header, with <c>--haproxy-protocol</c> or
/// <c>--haproxy-clientip</c>, to a live, in-process <c>surl --haproxy-protocol</c> over <c>http</c>,
/// <c>https</c>, <c>ftp</c> and <c>smtp</c> (ADR-0239): each transfer exits 0, the address curl
/// claims reaches surl's log, and without the option the header is answered <c>400</c> over
/// <c>http</c>. Inconclusive where no pinned build is installed for the platform.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlSendsProxyProtocolHeadersToSurlTests
{
    private const string Option = "--haproxy-protocol";

    // A documentation address (RFC 5737), which no real connection here comes from.
    private const string ClaimedAddress = "192.0.2.1";

    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Get_HaproxyProtocolOverHttp_ReceivesTheFile()
    {
        await using var surl = await StartSurlAsync("http", Option);

        var result = await RunUpstreamCurlAsync("-sS", Option, surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        await surl.WaitForLogAsync("PROXY protocol v1 header from 127.0.0.1:", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Get_HaproxyProtocolOverHttps_ReceivesTheFile()
    {
        await using var surl = await StartSurlAsync("https", Option, "--self-signed");

        var result = await RunUpstreamCurlAsync("-sS", "-k", Option, surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        await surl.WaitForLogAsync("PROXY protocol v1 header from 127.0.0.1:", TestContext.CancellationToken);
    }

    // curl sends the header on the control connection and again on the passive data connection.
    [TestMethod]
    public async Task Get_HaproxyProtocolOverFtp_ReceivesTheFile()
    {
        await using var surl = await StartSurlAsync("ftp", Option, "--allow-anonymous");

        var result = await RunUpstreamCurlAsync("-sS", Option, surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError + Environment.NewLine + surl.Diagnosis);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        await surl.WaitForLogAsync("PROXY protocol v1 header from 127.0.0.1:", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Send_HaproxyProtocolOverSmtp_DeliversTheMail()
    {
        await using var surl = await StartSurlAsync("smtp", Option, "--allow-anonymous");
        var directory = Directory.CreateTempSubdirectory("surl-conformance-proxy-mail-");
        try
        {
            var mail = Path.Combine(directory.FullName, "mail.txt");
            await File.WriteAllBytesAsync(mail, "Subject: hi\r\n\r\nhello\r\n"u8.ToArray(), TestContext.CancellationToken);

            var result = await RunUpstreamCurlAsync(
                "-sS", "-v", Option, "--mail-from", "a@x", "--mail-rcpt", "b@y", "-T", mail, surl.UrlOf("c"));

            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            StringAssert.Contains(result.StandardError, "< 250 ");
            await surl.WaitForLogAsync("PROXY protocol v1 header from 127.0.0.1:", TestContext.CancellationToken);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task Get_HaproxyClientIpOverHttp_ReceivesTheFileAndSurlLogsTheClaimedAddress()
    {
        await using var surl = await StartSurlAsync("http", Option);

        var result = await RunUpstreamCurlAsync("-sS", "--haproxy-clientip", ClaimedAddress, surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        await surl.WaitForLogAsync($": client {ClaimedAddress}:", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Get_HaproxyProtocolToSurlWithoutTheOption_IsAnswered400()
    {
        await using var surl = await StartSurlAsync("http");

        var result = await RunUpstreamCurlAsync("-sS", Option, "-i", surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        StringAssert.StartsWith(Encoding.ASCII.GetString(result.StandardOutput), "HTTP/1.1 400 ");
    }

    private Task<SurlOnLoopback> StartSurlAsync(string scheme, params string[] options) =>
        SurlOnLoopback.StartAsync(
            scheme,
            new Dictionary<string, byte[]> { ["hello.txt"] = Hello },
            [],
            ["-v", .. options],
            TestContext.CancellationToken);

    private Task<UpstreamCurlRunResult> RunUpstreamCurlAsync(params string[] arguments) =>
        PinnedUpstreamCurl.RunAsync(TestContext, arguments);
}
