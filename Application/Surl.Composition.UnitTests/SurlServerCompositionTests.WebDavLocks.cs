using System.Text;
using System.Text.RegularExpressions;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The one <c>WebDavState</c> of an instance reaching every HTTP listener (ADR-0213 decision 7, BL-2857): a lock taken over one
/// listener guards a <c>PUT</c> over another, a reset of the <c>webdav</c> store frees it, and two instances share nothing.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string FirstHttpListener = "http://127.0.0.1:8081";
    private const string SecondHttpListener = "http://127.0.0.1:8082";
    private const string LockBody =
        "<?xml version=\"1.0\"?><D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>";

    [TestMethod]
    public async Task ComposeAsync_WebDavUploads_ALockOverOneListenerGuardsAPutOverAnother()
    {
        await using var instance = await ServeWebDavAsync("--webdav", "--allow-uploads");
        Assert.IsTrue((await instance.SendAsync(FirstHttpListener, Put("/a.txt"))).StartsWith("HTTP/1.1 201 ", StringComparison.Ordinal));
        var token = TokenOf(await instance.SendAsync(FirstHttpListener, Lock("/a.txt")));

        var withoutToken = await instance.SendAsync(SecondHttpListener, Put("/a.txt"));
        var withToken = await instance.SendAsync(SecondHttpListener, Put("/a.txt", $"If: (<{token}>)\r\n"));

        StringAssert.StartsWith(withoutToken, "HTTP/1.1 423 ");
        StringAssert.StartsWith(withToken, "HTTP/1.1 204 ");
    }

    [TestMethod]
    public async Task ComposeAsync_WebDavUploads_AResetOfTheWebDavStoreFreesTheLock()
    {
        await using var instance = await ServeWebDavAsync("--webdav", "--allow-uploads");
        await instance.SendAsync(FirstHttpListener, Put("/a.txt"));
        await instance.SendAsync(FirstHttpListener, Lock("/a.txt"));
        var locked = await instance.SendAsync(FirstHttpListener, Put("/a.txt"));

        await instance.Serving.Stores.ResetAsync(new StoreName("webdav"), TestContext.CancellationToken);
        var afterReset = await instance.SendAsync(FirstHttpListener, Put("/a.txt"));

        StringAssert.StartsWith(locked, "HTTP/1.1 423 ");
        StringAssert.StartsWith(afterReset, "HTTP/1.1 204 ");
    }

    [TestMethod]
    public async Task ComposeAsync_WebDavUploads_PropfindListsTheLockAndOptionsAdvertisesClassTwo()
    {
        await using var instance = await ServeWebDavAsync("--webdav", "--allow-uploads");
        await instance.SendAsync(FirstHttpListener, Put("/a.txt"));
        await instance.SendAsync(FirstHttpListener, Lock("/a.txt"));

        var propfind = await instance.SendAsync(SecondHttpListener, "PROPFIND /a.txt HTTP/1.1\r\nHost: x\r\nDepth: 0\r\nConnection: close\r\n\r\n");
        var options = await instance.SendAsync(SecondHttpListener, "OPTIONS /a.txt HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");

        StringAssert.Contains(propfind, "lockdiscovery");
        StringAssert.Contains(propfind, "locktoken", propfind);
        StringAssert.Contains(options, "DAV: 1, 2");
    }

    [TestMethod]
    public async Task ComposeAsync_TwoWebDavInstances_ShareNoLocks()
    {
        await using var first = await ServeWebDavAsync("--webdav", "--allow-uploads");
        await using var second = await ServeWebDavAsync("--webdav", "--allow-uploads");
        await first.SendAsync(FirstHttpListener, Put("/a.txt"));
        await second.SendAsync(FirstHttpListener, Put("/a.txt"));
        await first.SendAsync(FirstHttpListener, Lock("/a.txt"));

        var inFirst = await first.SendAsync(FirstHttpListener, Put("/a.txt"));
        var inSecond = await second.SendAsync(FirstHttpListener, Put("/a.txt"));

        StringAssert.StartsWith(inFirst, "HTTP/1.1 423 ");
        StringAssert.StartsWith(inSecond, "HTTP/1.1 204 ");
    }

    [TestMethod]
    public async Task ComposeAsync_TwoWebDavInstancesWithOneRandomSeed_GrantTheSameFirstLockToken()
    {
        await using var first = await ServeWebDavAsync("--webdav", "--allow-uploads", "--random-seed", "7");
        await using var second = await ServeWebDavAsync("--webdav", "--allow-uploads", "--random-seed", "7");
        await first.SendAsync(FirstHttpListener, Put("/a.txt"));
        await second.SendAsync(FirstHttpListener, Put("/a.txt"));

        var firstToken = TokenOf(await first.SendAsync(FirstHttpListener, Lock("/a.txt")));
        var secondToken = TokenOf(await second.SendAsync(FirstHttpListener, Lock("/a.txt")));

        Assert.AreEqual(firstToken, secondToken);
    }

    private static string Put(string path, string extraFields = "") =>
        $"PUT {path} HTTP/1.1\r\nHost: x\r\n{extraFields}Content-Length: 2\r\nConnection: close\r\n\r\nhi";

    private static string Lock(string path) =>
        $"LOCK {path} HTTP/1.1\r\nHost: x\r\nContent-Type: application/xml\r\nContent-Length: {LockBody.Length}\r\nConnection: close\r\n\r\n{LockBody}";

    private static string TokenOf(string lockReply)
    {
        var match = Regex.Match(lockReply, "(?i)Lock-Token: <([^>]+)>");
        Assert.IsTrue(match.Success, lockReply);
        return match.Groups[1].Value;
    }

    private async Task<ServedWebDavInstance> ServeWebDavAsync(params string[] options)
    {
        var factory = new FakeListenerFactory();
        var seams = new StartTestSeams(factory);
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", FirstHttpListener, SecondHttpListener]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        var serving = start.Serving!;
        var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        return new ServedWebDavInstance(serving, factory, stop, serve, TestContext.CancellationToken);
    }

    /// <summary>One composed instance serving two HTTP listen URLs over fake connections, one request per connection.</summary>
    private sealed class ServedWebDavInstance(
        ComposedServing serving, FakeListenerFactory factory, CancellationTokenSource stop, Task serve, CancellationToken cancellationToken) : IAsyncDisposable
    {
        public ComposedServing Serving { get; } = serving;

        public async Task<string> SendAsync(string listenUrl, string request)
        {
            var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
            await factory.ConnectionsFor(listenUrl).WriteAsync(connection, cancellationToken);
            await connection.Disposed.Task.WaitAsync(cancellationToken);
            return Encoding.ASCII.GetString(connection.WrittenBytes);
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            await serve;
            await Serving.DisposeAsync();
            stop.Dispose();
        }
    }
}
