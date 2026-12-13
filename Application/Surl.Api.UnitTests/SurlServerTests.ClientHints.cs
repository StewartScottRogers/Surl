using System.Text;
using Surl.Cli;

namespace Surl.Api;

// BL-2775 (ADR-0226 decision 12): AcceptClientHints, CriticalClientHints and ClientHintVariants are --accept-ch, --critical-ch and --vary.
public sealed partial class SurlServerTests
{
    private async Task<string> ClientHintReplyToGetAsync(string extraRequestField)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(
            $"GET /a.html HTTP/1.1\r\nHost: x\r\n{extraRequestField}Connection: close\r\n\r\n"));
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.Files["a.html"] = "desktop page"u8.ToArray();
        options.Files["mobile.html"] = "mobile page"u8.ToArray();
        options.AcceptClientHints.Add("/a.html=Sec-CH-UA-Mobile");
        options.CriticalClientHints.Add("/a.html=Sec-CH-UA-Mobile");
        options.ClientHintVariants.Add("/a.html=Sec-CH-UA-Mobile:?1=mobile.html");

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        return Encoding.ASCII.GetString(connection.WrittenToClient);
    }

    [TestMethod]
    public async Task StartAsync_VariantRuleAndAMobileHint_ServesTheMobileFileWithVaryAndAcceptCh()
    {
        var reply = await ClientHintReplyToGetAsync("Sec-CH-UA-Mobile: ?1\r\n");

        StringAssert.Contains(reply, "mobile page");
        StringAssert.Contains(reply, "Vary: Sec-CH-UA-Mobile\r\n");
        StringAssert.Contains(reply, "Accept-CH: Sec-CH-UA-Mobile\r\n");
        StringAssert.Contains(reply, "Critical-CH: Sec-CH-UA-Mobile\r\n");
    }

    [TestMethod]
    public async Task StartAsync_VariantRuleAndNoHint_ServesTheOrdinaryFileWithVary()
    {
        var reply = await ClientHintReplyToGetAsync(string.Empty);

        StringAssert.Contains(reply, "desktop page");
        StringAssert.Contains(reply, "Vary: Sec-CH-UA-Mobile\r\n");
    }

    [TestMethod]
    public async Task StartAsync_ABadAcceptClientHint_ThrowsWithTheExitCodeAndTextSurlWritesForAcceptCh()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AcceptClientHints.Add("noequals");
        var expected = CommandLineParser.Parse([Http, "--accept-ch", "noequals"]).Failure!;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(expected.ExitCode, exception.ExitCode);
        Assert.AreEqual(expected.Message, exception.Lines[0]);
    }
}
