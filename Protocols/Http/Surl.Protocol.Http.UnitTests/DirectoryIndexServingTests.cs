using Surl.Content;
using Surl.Protocol.Abstractions;
using static Surl.Http2.Http2TestClient;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The directory index over HTTP/1.1, HTTP/2 and HTTP/3 (ADR-0006, amendment 8).</summary>
[TestClass]
public sealed class DirectoryIndexServingTests
{
    public TestContext TestContext { get; set; } = null!;

    private static UnitTestInMemoryContentFileSystem FileSystem() => StandardFileSystem()
        .AddDirectory(Path.Join(Root, "sub"))
        .AddFile(Path.Join(Root, "sub", "a b.txt"), "x"u8.ToArray(), FileTime)
        .AddDirectory(Path.Join(Root, "sub", "inner"));

    private static string RecordedIndex()
    {
        var response = Latin1(RecordedResponse("directory-redirect-followed"));

        return response[response.IndexOf("<!DOCTYPE", StringComparison.Ordinal)..];
    }

    [TestMethod]
    public async Task ServeAsync_RecordedGetOfADirectoryFollowingItsRedirect_Answers301ThenTheIndex()
    {
        var request = RecordedFixture.ReadRequestBytes("directory-redirect-followed");

        var (connection, _) = await ServeAsync([request], TestContext.CancellationToken, fileSystem: FileSystem());

        Assert.AreEqual(Latin1(RecordedResponse("directory-redirect-followed")), Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_Http2GetOfADirectory_AnswersTheIndex()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Concat(Start(), client.Get(1, "/sub/"))]);
        var server = new HttpProtocolServer(new ContentStore(Root, FileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy());

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(RecordedIndex(), response.BodyText);
        Assert.IsTrue(response.EndedOnData);
    }

    [TestMethod]
    public async Task ServeAsync_Http3GetOfADirectory_AnswersTheIndex()
    {
        using var client = new Http3TestClient();
        await client.StartAsync(TestContext.CancellationToken, fileSystem: FileSystem());

        client.Send(0, client.Request("GET", "/sub/"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual(RecordedIndex(), response.BodyText);
    }
}
