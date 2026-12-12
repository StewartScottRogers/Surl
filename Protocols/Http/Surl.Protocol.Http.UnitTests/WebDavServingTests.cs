using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Http2.Http2TestClient;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// <c>PROPFIND</c> and <c>OPTIONS</c> under <c>--webdav</c> (ADR-0213) as <see cref="HttpProtocolServer"/> and
/// <see cref="Http3ProtocolServer"/> write them over HTTP/1.1, HTTP/2 and HTTP/3.
/// </summary>
[TestClass]
public sealed class WebDavServingTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Http1Propfind_Is207WithTheMultistatusBody()
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii("PROPFIND / HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nDepth: 1\r\n\r\n")));

        await Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 207 Multi-Status\r\n");
        StringAssert.Contains(written, "Content-Type: application/xml; charset=utf-8\r\n");
        StringAssert.Contains(written, "<D:href>/file.txt</D:href>");
    }

    [TestMethod]
    public async Task ServeAsync_Http1PropfindWithoutDepth_Is403()
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii("PROPFIND / HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n")));

        await Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 403 Forbidden\r\n");
        StringAssert.Contains(written, "<D:propfind-finite-depth />");
    }

    [TestMethod]
    public async Task ServeAsync_Http1Options_AnswersDavAndAllow()
    {
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii("OPTIONS / HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n")));

        await Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(written, "Allow: OPTIONS, GET, HEAD, PROPFIND\r\nDAV: 1\r\nContent-Length: 0\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_Http2Propfind_Is207WithTheMultistatusBody()
    {
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Headers(1, RequestFields("PROPFIND", "/", ("depth", "1")), endStream: true));
        var connection = new InMemoryConnection([request]);

        await Server().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("207", response.Status);
        Assert.IsTrue(response.Fields.Any(field => field is { Name: "content-type", Value: "application/xml; charset=utf-8" }));
        StringAssert.Contains(response.BodyText, "<D:href>/file.txt</D:href>");
    }

    [TestMethod]
    public async Task ServeAsync_Http3Propfind_Is207WithTheMultistatusBody()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), WebDav = new PropfindAnswerer(Store()) };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, client.Request("PROPFIND", "/", ("depth", "1")), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("207", response.Status);
        Assert.Contains("content-type: application/xml; charset=utf-8", response.RegularFields);
        StringAssert.Contains(response.BodyText, "<D:href>/file.txt</D:href>");
    }

    private const string ExclusiveLockInfo = "<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>";

    [TestMethod]
    public async Task ServeAsync_Http1Lock_Is200WithLockTokenAndTheLockdiscoveryBody()
    {
        var request = $"LOCK /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nContent-Length: {ExclusiveLockInfo.Length}\r\n\r\n{ExclusiveLockInfo}";
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii(request)));

        await LockingServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(written, "Lock-Token: <");
        StringAssert.Contains(written, "lockdiscovery");
    }

    [TestMethod]
    public async Task ServeAsync_Http2Lock_Is200WithLockTokenAndTheLockdiscoveryBody()
    {
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Headers(1, RequestFields("LOCK", "/file.txt"), endStream: false), Data(1, ExclusiveLockInfo, endStream: true));
        var connection = new InMemoryConnection([request]);

        await LockingServer().ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.IsTrue(response.Fields.Any(field => field.Name == "lock-token"));
        StringAssert.Contains(response.BodyText, "lockdiscovery");
    }

    [TestMethod]
    public async Task ServeAsync_Http3Lock_Is200WithLockTokenAndTheLockdiscoveryBody()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), WebDav = new PropfindAnswerer(Store()), WebDavState = new WebDavState(new FixedTimeProvider(Now)) };
        await client.StartAsync(TestContext.CancellationToken, allowUploads: true);

        client.Send(0, [.. client.Request("LOCK", "/file.txt"), .. Http3TestClient.Frame(Http3FrameType.Data, Ascii(ExclusiveLockInfo))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.IsTrue(response.RegularFields.Any(field => field.StartsWith("lock-token: <", StringComparison.Ordinal)));
        StringAssert.Contains(response.BodyText, "lockdiscovery");
    }

    [TestMethod]
    public async Task ServeAsync_Http2Move_Is201WithNoBodyAndTheSourceIsGone()
    {
        var store = Store(allowUploads: true);
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { WebDav = new PropfindAnswerer(store) };
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Headers(1, RequestFields("MOVE", "/file.txt", ("destination", "/moved.txt")), endStream: true));
        var connection = new InMemoryConnection([request]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("201", response.Status);
        Assert.AreEqual(string.Empty, response.BodyText);
        var reader = new Http2TestClient();
        var afterwards = new InMemoryConnection([Concat(Start(), reader.Headers(1, RequestFields("GET", "/file.txt"), endStream: true), reader.Headers(3, RequestFields("GET", "/moved.txt"), endStream: true))]);
        await server.ServeAsync(afterwards, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        var reads = Responses(afterwards.WrittenBytes);
        Assert.AreEqual("404", reads[1].Status);
        Assert.AreEqual("200", reads[3].Status);
    }

    [TestMethod]
    public async Task ServeAsync_Http3Move_Is201AndTheSourceIsGone()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), WebDav = new PropfindAnswerer(Store()) };
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        fileSystem.CreateDirectory(Root);
        using (var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(Root, "file.txt")))
        {
            stream.Write("x"u8);
        }

        await client.StartAsync(TestContext.CancellationToken, fileSystem: fileSystem, allowUploads: true);

        client.Send(0, client.Request("MOVE", "/file.txt", ("destination", "/moved.txt")), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);


        var response = client.Response(0);
        Assert.AreEqual("201", response.Status);
        Assert.AreEqual(string.Empty, response.BodyText);
        client.Send(4, client.Request("GET", "/file.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(4), TestContext.CancellationToken);
        Assert.AreEqual("404", client.Response(4).Status);
    }

    private static HttpProtocolServer LockingServer()
    {
        var store = Store(allowUploads: true);
        var state = new WebDavState(new FixedTimeProvider(Now));

        return new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { WebDav = new PropfindAnswerer(store, state), WebDavState = state };
    }

    private static ContentStore Store(bool allowUploads = false)
    {
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        using (var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, "file.txt")))
        {
            stream.Write("x"u8);
        }

        return new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot with { AllowUploads = allowUploads });
    }

    private static HttpProtocolServer Server()
    {
        var store = Store();

        return new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { WebDav = new PropfindAnswerer(store) };
    }
}
