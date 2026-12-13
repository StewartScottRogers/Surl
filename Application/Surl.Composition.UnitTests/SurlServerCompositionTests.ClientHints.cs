using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--accept-ch</c>, <c>--critical-ch</c> and <c>--vary</c> reaching the composed HTTP server and HTTP/3 server (ADR-0226,
/// BL-2774), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    [TestMethod]
    public async Task ComposeAsync_HttpWithAcceptChAndCriticalCh_AddsBothLinesToTheReply()
    {
        var reply = await ReplyToHttpGetAsync("/page.txt", string.Empty, "--accept-ch", "*=Sec-CH-UA-Mobile", "--critical-ch", "*=Sec-CH-UA-Mobile");

        StringAssert.Contains(reply, "\r\nAccept-CH: Sec-CH-UA-Mobile\r\n");
        StringAssert.Contains(reply, "\r\nCritical-CH: Sec-CH-UA-Mobile\r\n");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithAVaryRule_ServesTheChosenFileAndNamesTheFieldInVary()
    {
        var reply = await ReplyToHttpGetAsync(
            "/page.txt",
            "Sec-CH-UA-Mobile: ?1\r\n",
            "--seed", "content:put_file;request_path=/page.txt;contents=plain",
            "--seed", "content:put_file;request_path=/mobile.txt;contents=mobile",
            "--vary", "/page.txt=Sec-CH-UA-Mobile:?1=mobile.txt");

        StringAssert.EndsWith(reply, "mobile");
        StringAssert.Contains(reply, "\r\nVary: Sec-CH-UA-Mobile\r\n");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithNoClientHintOption_RepliesAsBefore()
    {
        var reply = await ReplyToHttpGetAsync("/page.txt", string.Empty);

        Assert.DoesNotContain("Accept-CH", reply);
        Assert.DoesNotContain("Vary", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithAcceptCh_AddsItsFieldToTheReply()
    {
        var fields = await ReplyFieldsToOneHttp3GetAsync("--accept-ch", "*=Sec-CH-UA-Mobile");

        CollectionAssert.Contains(fields, "accept-ch: Sec-CH-UA-Mobile");
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithAVaryRuleOnly_ComposesWithoutAnAdvertisement()
    {
        var fields = await ReplyFieldsToOneHttp3GetAsync("--vary", "/absent=Accept-Language:de=/de.txt");

        Assert.IsFalse(fields.Any(field => field.StartsWith("accept-ch", StringComparison.Ordinal)));
    }

    private async Task<string> ReplyToHttpGetAsync(string path, string extraFields, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: x\r\n{extraFields}Connection: close\r\n\r\n"));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }
}
