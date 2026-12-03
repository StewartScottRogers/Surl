using Surl.Content;
using Surl.Hpack;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Http2.Http2TestClient;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>PUT</c> under <c>--allow-uploads</c> to a file the content store holds read-only is the
/// <c>403 Forbidden</c> every upload the store does not permit gets, over HTTP/1.1, HTTP/2 and
/// HTTP/3, and the file keeps its bytes (ADR-0198, decision 3).
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string ReadOnlyBody = "keep me";

    // The head of the not-permitted PUT's answer (ADR-0133, decision 2), on the recorded clock,
    // up to where a Connection field would follow, and its body.
    private const string ForbiddenHead =
        "HTTP/1.1 403 Forbidden\r\n"
        + "Date: Mon, 28 Sep 2026 12:00:00 GMT\r\n"
        + "Server: surl\r\n"
        + "Content-Type: text/plain; charset=utf-8\r\n"
        + "Content-Length: 14\r\n";

    private const string ForbiddenBody = "403 Forbidden\n";

    [TestMethod]
    public async Task ServeAsync_EmptyPutToAReadOnlyFile_Sends403KeepsTheConnectionAndLeavesTheFile()
    {
        var (fileSystem, store) = ReadOnlyFileStore();

        var (connection, log) = await ServeWithStoreAsync(store, Ascii(
            "PUT /ro.txt HTTP/1.1\r\nHost: h\r\nContent-Length: 0\r\n\r\n"
            + "GET /ro.txt HTTP/1.1\r\nHost: h\r\n\r\n"));

        var written = Latin1(connection.WrittenBytes);
        StringAssert.StartsWith(written, ForbiddenHead + "\r\n" + ForbiddenBody + "HTTP/1.1 200 OK\r\n");
        StringAssert.EndsWith(written, "\r\n\r\n" + ReadOnlyBody);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(ReadOnlyBody, Latin1(ReadStored(fileSystem, "ro.txt")));
        Assert.AreEqual("PUT /ro.txt: 403, the upload could not be opened (NotPermitted)", log.Notes[0]);
    }

    // As the PUT of a hidden file, which the store has never permitted: the unread body closes
    // the connection, in order and without a reset.
    [TestMethod]
    [DataRow("/ro.txt", DisplayName = "A read-only file")]
    [DataRow("/.hidden", DisplayName = "A hidden file")]
    public async Task ServeAsync_PutWithABodyTheStoreDoesNotPermit_Sends403AndClosesLeavingTheFile(string target)
    {
        var (fileSystem, store) = ReadOnlyFileStore();

        var (connection, _) = await ServeWithStoreAsync(store, Ascii($"PUT {target} HTTP/1.1\r\nHost: h\r\nContent-Length: 3\r\n\r\nnew"));

        Assert.AreEqual(ForbiddenHead + "Connection: close\r\n\r\n" + ForbiddenBody, Latin1(connection.WrittenBytes));
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(ReadOnlyBody, Latin1(ReadStored(fileSystem, "ro.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_PutExpectingContinueToAReadOnlyFile_Sends403Without100ContinueOrReadingTheBody()
    {
        var (fileSystem, store) = ReadOnlyFileStore();
        var head = Ascii("PUT /ro.txt HTTP/1.1\r\nHost: h\r\nContent-Length: 3\r\nExpect: 100-continue\r\n\r\n");
        var connection = new InMemoryConnection([head, Ascii("new")]);
        var counting = new ReadCountingConnection(connection);

        await new HttpProtocolServer(store, new AnonymousAuthenticationPolicy())
            .ServeAsync(counting, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Latin1(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 403 Forbidden\r\n");
        Assert.DoesNotContain("100 Continue", written);
        Assert.AreEqual(head.Length, counting.BytesReadBeforeFirstWrite, "No body byte was read before the answer.");
        Assert.AreEqual(ReadOnlyBody, Latin1(ReadStored(fileSystem, "ro.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_PutToAFileMadeReadOnlyWhileItArrives_Is403AtCommitAndLeavesTheFile()
    {
        var (fileSystem, marking, store) = MarkingUploadStore();
        var body = new UnitTestCopyingRequestBody(RecordedUpload, beforeCopy: () => marking.MarkReadOnly(Path.Join(UploadRoot, "ro.txt")));
        var log = new RecordingExchangeLog();

        var answer = await UploadAnswerer(store, log: log).AnswerAsync(Request("PUT", "/ro.txt", body), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Forbidden, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        Assert.IsFalse(answer.LeavesRequestBodyUnread);
        Assert.AreEqual(1, body.CopyCount);
        Assert.AreEqual(ReadOnlyBody, Latin1(ReadStored(fileSystem, "ro.txt")));
        CollectionAssert.AreEqual(new[] { "ro.txt" }, fileSystem.EnumerateDirectoryEntryNames(UploadRoot).ToArray(), "No temporary file is left.");
    }

    [TestMethod]
    public async Task ServeAsync_Http2PutToAReadOnlyFile_Answers403OnItsStream()
    {
        var (fileSystem, store) = ReadOnlyFileStore();
        var client = new Http2TestClient();
        var request = Concat(Start(), client.Headers(1, RequestFields("PUT", "/ro.txt", ("content-length", "3")), endStream: false), Data(1, "new", endStream: true));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));

        await new HttpProtocolServer(store, new AnonymousAuthenticationPolicy())
            .ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var response = Responses(connection.WrittenBytes)[1];
        Assert.AreEqual("403", response.Status);
        Assert.AreEqual("403 Forbidden\n", response.BodyText);
        Assert.AreNotEqual(Http2ErrorCode.InternalError, response.ResetCode, "The stream is answered, not reset for a fault.");
        Assert.AreEqual(ReadOnlyBody, Latin1(ReadStored(fileSystem, "ro.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_Http3PutToAReadOnlyFile_Answers403OnItsStream()
    {
        var fileSystem = new UnitTestReadOnlyMarkingContentFileSystem(StandardFileSystem());
        fileSystem.MarkReadOnly(Path.Join(Root, "file.txt"));
        using var client = new Http3TestClient();
        await client.StartAsync(TestContext.CancellationToken, fileSystem: fileSystem, allowUploads: true);

        client.Send(0, [.. client.Request("PUT", "/file.txt", ("content-length", "3")), .. Http3TestClient.Frame(Http3FrameType.Data, Ascii("new"))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var response = client.Response(0);
        Assert.AreEqual("403", response.Status);
        Assert.AreEqual("403 Forbidden\n", response.BodyText);
        Assert.IsTrue(response.Fin);
        Assert.IsNull(client.CloseCode);
    }

    // An upload store whose ro.txt holds ReadOnlyBody and is not yet marked read-only.
    private static (InMemoryContentFileSystem FileSystem, UnitTestReadOnlyMarkingContentFileSystem Marking, ContentStore Store) MarkingUploadStore()
    {
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        WriteStored(fileSystem, "ro.txt", ReadOnlyBody);
        var marking = new UnitTestReadOnlyMarkingContentFileSystem(fileSystem);

        return (fileSystem, marking, new ContentStore(UploadRoot, marking, new ContentExposureOptions { AllowUploads = true }));
    }

    private static (InMemoryContentFileSystem FileSystem, ContentStore Store) ReadOnlyFileStore()
    {
        var (fileSystem, marking, store) = MarkingUploadStore();
        marking.MarkReadOnly(Path.Join(UploadRoot, "ro.txt"));

        return (fileSystem, store);
    }
}
