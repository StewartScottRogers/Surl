using System.Reflection;
using Surl.Api;
using Surl.Composition;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a test suite reads the logins a server judged from its event stream (BL-3067, FR-060), and its server
/// goes on serving when a subscriber stops reading. The pinned upstream curl plays the code under test.
/// Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInLoginEventRecipeTests
{
    private const string Account = "judged";
    private const string Password = "right-secret-5171";
    private const string WrongPassword = "wrong-secret-9043";
    private const int FileLength = 1_048_576;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("http", "/hello.txt", 22)]
    [DataRow("ftp", "/hello.txt", 67)]
    [DataRow("imap", "/", 67)]
    [DataRow("pop3", "/", 67)]
    public async Task AcceptedAndRefusedLogin_OnTheEventStream_NameTheAccountAndNeverTheSecret(string scheme, string path, int refusedExitCode)
    {
        // Arrange: one server with one account.
        await using var server = await StartAsync([scheme], options => options.Accounts.Add(new SurlAccount(Account, Password)));

        // Act: the code under test logs in with the right password and then with a wrong one.
        var accepted = await FetchAsync(server, scheme, path, Password);
        var refused = await FetchAsync(server, scheme, path, WrongPassword);
        await server.WaitForEventAsync(LoginJudged(scheme), WaitLimit, TestContext.CancellationToken);

        await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.ExchangeEnded, Scheme = scheme }, WaitLimit, TestContext.CancellationToken);
        var exchange = server.FindExchanges(new SurlEventQuery { Scheme = scheme })[0];
        Assert.AreEqual(server.BoundUrls.Single(bound => bound.Scheme == scheme), exchange.ListenUrl);
        Assert.AreNotEqual(0, exchange.Received.Length, "the exchange's bytes from curl");
        Assert.AreNotEqual(0, exchange.Sent.Length, "the exchange's bytes to curl");
        // Assert: both judgments are on the stream, and no event of any kind says either password.
        Assert.AreEqual(0, accepted.ExitCode, accepted.StandardError);
        Assert.AreEqual(refusedExitCode, refused.ExitCode, refused.StandardError);
        var logins = server.FindEvents(LoginJudged(scheme)).Cast<LoginJudgedEvent>().ToArray();
        Assert.IsTrue(logins.Any(login => login.IsAccepted && login.Account == Account), "an accepted login");
        Assert.IsTrue(logins.Any(login => !login.IsAccepted && login.Account == Account), "a refused login");
        foreach (var published in server.FindEvents(new SurlEventQuery()).Select(published => published.ToString()!))
        {
            Assert.DoesNotContain(Password, published);
            Assert.DoesNotContain(WrongPassword, published);
        }
    }

    [TestMethod]
    public async Task Transfers_WhileSubscribersReadNothingAndTheStreamIsFull_AllComplete()
    {
        // Arrange: two subscribers that read nothing. One is a subscription of the server's own event stream with
        // room for one event, bytes asked for, which is never read; Surl.Api hands out no raw subscription, so the
        // stream is taken from the composed serving. The other is a callback that never returns.
        await using var server = await StartAsync(["http", "ftp"], options => options.AllowAnonymous = true);
        await using var unread = StreamOf(server).Subscribe(new Core.SurlEventSubscriptionOptions { Capacity = 1, IncludeBytes = true });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stuck = server.OnEvent(
            new SurlEventQuery(),
            async (_, cancellationToken) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            });

        // Act: the code under test transfers a mebibyte several times over each protocol.
        var results = new List<UpstreamCurlRunResult>();
        foreach (var scheme in new[] { "http", "ftp", "http", "ftp" })
        {
            results.Add(await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "-m", "30", UrlOf(server, scheme, "/large.bin")));
        }

        // Assert: every transfer completed whole, the callback was stuck and the unread subscription was full.
        await entered.Task.WaitAsync(WaitLimit, TestContext.CancellationToken);
        foreach (var result in results)
        {
            Assert.AreEqual(0, result.ExitCode, result.StandardError);
            Assert.HasCount(FileLength, result.StandardOutput);
        }

        Assert.IsGreaterThan(0L, unread.DroppedEventCount);
    }

    private static SurlEventQuery LoginJudged(string scheme) => new() { Kind = SurlEventKind.LoginJudged, Scheme = scheme };

    private static Core.SurlEventStream StreamOf(SurlServer server)
    {
        var field = typeof(SurlServer).GetField("composedServing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return ((ComposedServing)field.GetValue(server)!).Events;
    }

    private static string UrlOf(SurlServer server, string scheme, string path)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == scheme);
        return $"{scheme}://{url.Host}:{url.Port}{path}";
    }

    private Task<UpstreamCurlRunResult> FetchAsync(SurlServer server, string scheme, string path, string password) =>
        PinnedUpstreamCurl.RunAsync(TestContext, "-sS", "--fail", "-m", "30", "-u", $"{Account}:{password}", UrlOf(server, scheme, path));

    private Task<SurlServer> StartAsync(string[] schemes, Action<SurlServerOptions> configure)
    {
        var options = new SurlServerOptions { RecordExchanges = true, AllowPlaintextAuthentication = true };
        foreach (var scheme in schemes)
        {
            options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        }

        options.Files["hello.txt"] = "hello\n"u8.ToArray();
        options.Files["large.bin"] = new byte[FileLength];
        configure(options);
        return SurlServer.StartAsync(options, TestContext.CancellationToken);
    }
}
