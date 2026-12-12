using System.Text;
using System.Text.Json;
using Surl.Cli;

namespace Surl.Api;

// BL-2629: SurlServerOptions.OAuth2Clients, OAuth2TokenPath, OAuth2TokenLifetime and OAuth2AllowPlainHttp are
// --oauth2-client, --oauth2-token-path, --oauth2-token-lifetime and --oauth2-allow-http (ADR-0211 decisions 3 and 7).
public sealed partial class SurlServerTests
{
    private const string OAuth2Secret = "s3cret-value-for-the-test";

    private static SurlServerOptions OAuth2Options(ManualTimeProvider clock)
    {
        var options = ApiTestSeams.Options(Http);
        options.OAuth2Clients.Add(new SurlOAuth2Client("app", OAuth2Secret));
        options.OAuth2AllowPlainHttp = true;
        options.AllowPlaintextAuthentication = true;
        options.OAuth2TokenPath = "/oauth/token";
        options.OAuth2TokenLifetime = TimeSpan.FromSeconds(30);
        options.Accounts.Add(new SurlAccount("alice", "pw")); options.Files["hello.txt"] = "hello"u8.ToArray();
        options.TimeProvider = clock;
        return options;
    }

    private static string TokenRequest(string secret)
    {
        const string body = "grant_type=client_credentials";
        return $"POST /oauth/token HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\n"
            + $"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes("app:" + secret))}\r\n"
            + $"Content-Type: application/x-www-form-urlencoded\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
    }

    [TestMethod]
    public async Task StartAsync_OAuth2Client_GetsATokenFetchesAFileWithItAndIsRefusedOnceTheLifetimePasses()
    {
        var seams = new ApiTestSeams();
        var clock = new ManualTimeProvider();
        await using var server = await SurlServer.StartAsync(OAuth2Options(clock), seams.Host, TestContext.CancellationToken);

        var tokenReply = await ServeAsync(seams, "http", TokenRequest(OAuth2Secret));
        var token = JsonDocument.Parse(tokenReply[(tokenReply.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..])
            .RootElement.GetProperty("access_token").GetString()!;
        var fetched = await ServeAsync(seams, "http", HttpGetWithBearer(token));
        clock.Advance(TimeSpan.FromSeconds(31));
        var refusedConnection = new FakeConnection(Encoding.ASCII.GetBytes(HttpGetWithBearer(token)));
        seams.ListenerFactory.Accept("http", refusedConnection);
        await clock.WaitForTimerAsync(TimeSpan.FromSeconds(1), TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        await refusedConnection.Disposed.WaitAsync(ExchangeTimeLimit, TestContext.CancellationToken);
        var refused = Encoding.ASCII.GetString(refusedConnection.WrittenToClient);

        StringAssert.StartsWith(tokenReply, "HTTP/1.1 200 OK\r\n");
        StringAssert.StartsWith(fetched, "HTTP/1.1 200 OK\r\n");
        StringAssert.EndsWith(fetched, "hello");
        StringAssert.StartsWith(refused, "HTTP/1.1 401 ");
        StringAssert.Contains(refused, "WWW-Authenticate: Bearer");
        StringAssert.Contains(refused, "error=\"invalid_token\"");
        Assert.DoesNotContain("hello", refused[(refused.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
    }

    [TestMethod]
    public async Task StartAsync_OAuth2ClientWithAWrongSecret_IsAnsweredInvalidClient()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(OAuth2Options(new ManualTimeProvider()), seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", TokenRequest("wrong"));

        StringAssert.StartsWith(reply, "HTTP/1.1 401 ");
        StringAssert.Contains(reply, "invalid_client");
    }

    [TestMethod]
    public async Task StartAsync_OAuth2ClientOnAPlainHttpListenerWithoutTheLoosening_ThrowsWithSurlsRefusalAndNoSecret()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.OAuth2Clients.Add(new SurlOAuth2Client("app", OAuth2Secret));
        var expected = CommandLineParser.Parse([Http, "--oauth2-client", "app:" + OAuth2Secret]).Failure!;

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.AreEqual(expected.ExitCode, exception.ExitCode);
        Assert.AreEqual(expected.Message, exception.Lines[0]);
        Assert.DoesNotContain(OAuth2Secret, string.Concat(exception.Lines));
    }

    [TestMethod]
    public async Task StartAsync_OAuth2ClientWithATooLongSecret_ThrowsWithoutEchoingIt()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.OAuth2AllowPlainHttp = true;
        var longSecret = new string('x', 300);
        options.OAuth2Clients.Add(new SurlOAuth2Client("app", longSecret));

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

        Assert.DoesNotContain(longSecret, string.Concat(exception.Lines));
        Assert.DoesNotContain(longSecret, exception.Message);
    }

    [TestMethod]
    public async Task StartAsync_OAuth2ClientSecret_IsNeverWrittenToTheLog()
    {
        var seams = new ApiTestSeams();
        var log = new StringWriter();
        var options = OAuth2Options(new ManualTimeProvider());
        options.Log = log;
        options.LogLevel = Surl.Output.LogLevel.Verbose;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await ServeAsync(seams, "http", TokenRequest(OAuth2Secret));

        Assert.DoesNotContain(OAuth2Secret, log.ToString());
        StringAssert.Contains(log.ToString(), "--oauth2-allow-http");
    }
}
