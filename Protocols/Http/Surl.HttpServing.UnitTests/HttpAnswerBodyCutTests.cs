using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using static Surl.HttpServing.HttpServingHarness;

namespace Surl.HttpServing;

/// <summary>What a fault rule's cut writes of each kind of response body, and where it stops (BL-2988).</summary>
[TestClass]
public sealed class HttpAnswerBodyCutTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly string Root = Path.Join(Path.GetTempPath(), "surl-cut-tests");

    private static readonly string File = Path.Join(Root, "f");

    private int publishedCuts;

    [TestMethod]
    public void Cutting_NoBody_IsUnchanged() =>
        Assert.AreSame(HttpAnswerBody.None, Cut(1).Cutting(HttpAnswerBody.None));

    [TestMethod]
    public void Cutting_ABodyNoLongerThanTheCount_IsUnchanged()
    {
        var store = Store("abcdef", out var mapping);
        HttpAnswerBody[] bodies =
        [
            new HttpAnswerBody.Bytes(Ascii("abcdef")),
            new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.WholeFile(6)),
            new HttpAnswerBody.ContentFileParts(store, mapping, [new ContentFilePart(Ascii("p"), ContentByteRange.Select(6, 0, 3))], Ascii("e")),
        ];

        foreach (var body in bodies)
        {
            Assert.AreSame(body, Cut(6).Cutting(body));
        }
    }

    [TestMethod]
    public async Task Cutting_BytesPastTheCount_WritesUpToItThenFailsAndSaysSoOnce()
    {
        var (written, failure) = await SendAsync(Cut(4).Cutting(new HttpAnswerBody.Bytes(Ascii("abcdef"))));

        Assert.AreEqual("abcd", written);
        Assert.AreEqual("The response was cut by a fault rule after 4 body bytes.", failure?.Message);
        Assert.AreEqual(1, publishedCuts);
    }

    [TestMethod]
    public async Task Cutting_AFileRangePastTheCount_WritesUpToItThenFails()
    {
        var store = Store("abcdef", out var mapping);

        var (written, failure) = await SendAsync(Cut(3).Cutting(new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.Select(6, 1, 5))));

        Assert.AreEqual("bcd", written);
        Assert.IsNotNull(failure);
        Assert.AreEqual(1, publishedCuts);
    }

    [TestMethod]
    public async Task Cutting_AFileThatShrankShortOfTheCount_FailsWithoutSayingACutWasMade()
    {
        var store = Store("ab", out var mapping);

        var (written, failure) = await SendAsync(Cut(4).Cutting(new HttpAnswerBody.ContentFile(store, mapping, ContentByteRange.WholeFile(6))));

        Assert.AreEqual("ab", written);
        Assert.Contains("shrank to 2 bytes", failure!.Message);
        Assert.AreEqual(0, publishedCuts);
    }

    [TestMethod]
    public async Task Cutting_AStreamedBody_CountsEveryPieceAndKeepsItsEndDeadline()
    {
        var dueAt = Now;
        var body = new HttpAnswerBody.Streamed(async (write, token) =>
        {
            await write(Ascii("ab"), token);
            await write(Ascii("cd"), token);
            await write(Ascii("ef"), token);
        })
        {
            EndWriteDueAt = () => dueAt,
        };

        var cut = (HttpAnswerBody.Streamed)Cut(3).Cutting(body);
        var (written, failure) = await SendAsync(cut);

        Assert.AreEqual("abc", written);
        Assert.IsNotNull(failure);
        Assert.AreEqual(dueAt, cut.EndWriteDueAt());
        Assert.AreEqual(3, Cut(3).AfterBytes);
    }

    [TestMethod]
    public async Task WriteAsync_ACutBytesBodyOverHttp11_KeepsItsContentLengthAndAbortsTheConnection()
    {
        var connection = new InMemoryConnection([]);
        var log = new RecordingExchangeLog();
        var answer = new HttpAnswer(HttpStatus.Ok, [new("Content-Length", "6")], new HttpAnswerBody.Bytes(Ascii("abcdef")), IsRefusal: false, LeavesRequestBodyUnread: false)
        {
            BodyCut = Cut(2),
        };

        var keepsOpen = await Writer(connection, log).WriteAsync(answer, Head(new Version(1, 1)));

        Assert.IsFalse(keepsOpen);
        Assert.IsTrue(connection.Aborted);
        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 6\r\n\r\nab", Latin1(connection.WrittenBytes));
        Assert.IsTrue(log.Notes.Any(note => note.EndsWith("The connection was aborted.", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task WriteAsync_ACutStreamedBodyOverHttp11_SendsTheChunksUpToTheCutAndNoLastChunk()
    {
        var connection = new InMemoryConnection([]);
        var body = new HttpAnswerBody.Streamed((write, token) => write(Ascii("abcdef"), token).AsTask());
        var answer = new HttpAnswer(HttpStatus.Ok, [], body, IsRefusal: false, LeavesRequestBodyUnread: false) { BodyCut = Cut(2) };

        await Writer(connection, new RecordingExchangeLog()).WriteAsync(answer, Head(new Version(1, 1)));

        Assert.AreEqual("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n2\r\nab\r\n", Latin1(connection.WrittenBytes));
        Assert.IsTrue(connection.Aborted);
    }

    private static HttpRequestHead Head(Version version) => new("GET", "/", version, [new HttpRequestField("Host", "a")]);

    private Http1AnswerWriter Writer(InMemoryConnection connection, RecordingExchangeLog log)
    {
        var context = Context(log, new FixedTimeProvider(Now), TestContext.CancellationToken);

        var reader = new HttpConnectionReader(connection, context.Limits.MaxRequestHeadBytes);

        return new Http1AnswerWriter(connection, new HttpUnreadRequestDrainer(reader, context), context);
    }

    private HttpAnswerBodyCut Cut(long afterBytes) => new(afterBytes, () => publishedCuts++);

    private static ContentStore Store(string text, out ContentPathMapping mapping)
    {
        var fileSystem = new UnitTestInMemoryContentFileSystem()
            .AddDirectory(Root)
            .AddFile(File, Encoding.ASCII.GetBytes(text), Now);
        var store = new ContentStore(Root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);
        mapping = store.MapRequestPath("/f");

        return store;
    }

    private async Task<(string Written, IOException? Failure)> SendAsync(HttpAnswerBody body)
    {
        var written = new StringBuilder();
        try
        {
            await ((HttpAnswerBody.Streamed)body).WriteAsync(
                (piece, _) =>
                {
                    written.Append(Encoding.ASCII.GetString(piece.Span));

                    return ValueTask.CompletedTask;
                },
                TestContext.CancellationToken);
        }
        catch (HttpAnswerBodyCutException failure)
        {
            return (written.ToString(), failure);
        }

        return (written.ToString(), null);
    }
}
