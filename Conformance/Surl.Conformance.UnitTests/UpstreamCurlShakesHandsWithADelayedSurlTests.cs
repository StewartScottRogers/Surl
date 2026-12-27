namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build completes its TLS handshake with a live, in-process <c>surl</c> that a
/// <c>--fault</c> delay holds just before it: an <c>Accept</c>-stage delay on <c>https</c>, where curl's
/// ClientHello arrives during the hold, and a delayed <c>STARTTLS</c> on <c>smtp</c>, where curl waits for
/// the <c>220</c> before it sends one (ADR-0141, amendment 4). Inconclusive where no pinned build is
/// installed for the platform.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlShakesHandsWithADelayedSurlTests
{
    private static readonly byte[] Hello = "hello from surl\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetOverHttps_WithAnAcceptDelay_ExitsZeroWithTheFilesBytes()
    {
        await using var surl = await SurlOnLoopback.StartAsync(
            "https",
            new Dictionary<string, byte[]> { ["hello.txt"] = Hello },
            [],
            ["-v", "--self-signed", "--fault", "delay;stage=accept;scheme=https;ms=500"],
            TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-k", surl.UrlOf("hello.txt"));

        Assert.AreEqual(0, result.ExitCode, result.StandardError + Environment.NewLine + surl.Diagnosis);
        CollectionAssert.AreEqual(Hello, result.StandardOutput);
        await surl.WaitForLogAsync("held for 0.5 s by fault rule f1.", TestContext.CancellationToken);
        await surl.WaitForLogAsync("TLS handshake completed:", TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task SendOverSmtp_SslReqdWithADelayedStartTls_ExitsZero()
    {
        var mail = Path.GetTempFileName();

        try
        {
            await File.WriteAllBytesAsync(mail, "Subject: hi\r\n\r\nhello\r\n"u8.ToArray(), TestContext.CancellationToken);
            await using var surl = await SurlOnLoopback.StartInMemoryAsync(
                "smtp",
                ["-v", "--self-signed", "--allow-anonymous", "--fault", "delay;stage=command;scheme=smtp;command=STARTTLS;ms=500"],
                TestContext.CancellationToken);

            var result = await PinnedUpstreamCurl.RunAsync(
                TestContext,
                "-sS", "-v", "-k", "--ssl-reqd", "--mail-from", "a@x", "--mail-rcpt", "b@y", "-T", mail,
                $"smtp://{surl.BaseUrl.Host}:{surl.BaseUrl.Port}/c");

            Assert.AreEqual(0, result.ExitCode, result.StandardError + Environment.NewLine + surl.Diagnosis);
            StringAssert.Contains(result.StandardError, "STARTTLS");
            await surl.WaitForLogAsync("STARTTLS held for 0.5 s by fault rule f1.", TestContext.CancellationToken);
        }
        finally
        {
            File.Delete(mail);
        }
    }
}
