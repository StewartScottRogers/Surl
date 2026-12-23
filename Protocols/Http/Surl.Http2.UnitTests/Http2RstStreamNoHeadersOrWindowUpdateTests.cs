using System.Net;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// After an <c>RST_STREAM</c> in either direction no <c>HEADERS</c>, <c>CONTINUATION</c>, stream <c>WINDOW_UPDATE</c> or
/// further <c>RST_STREAM</c> is written on its stream (RFC 9113 sections 5.1 and 5.4.2; BL-2972), and a header block that is
/// refused never reaches the HPACK encoder (section 4.3).
/// </summary>
[TestClass]
public sealed class Http2RstStreamNoHeadersOrWindowUpdateTests
{
    private static readonly Http2PingFrame PingBehindTheReset = new(false, 2972);

    private static readonly HpackHeaderField[] Answer = [new(":status", "200"), new("x-kept-in-the-table", "surl")];

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task HeadersAndTrailers_AfterTheClientsRstStream_WriteNothingAndTheNextStreamsBlockDecodes()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start()[Http2TestClient.Preface.Length..],
                client.Get(1, "/"),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)),
                Http2TestClient.Frame(PingBehindTheReset),
                client.Get(3, "/")),
        ]);
        var refusals = new List<Exception?>();
        var firstStreamIsDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new DelegateHandler(async stream =>
        {
            if (stream.Id == 1)
            {
                await UntilThePingIsAnsweredAsync(connection);
                refusals.Add(await CaughtAsync(() => stream.WriteHeadersAsync(Answer, endStream: false)));
                refusals.Add(await CaughtAsync(() => stream.WriteTrailersAsync(Answer[1..])));
                firstStreamIsDone.SetResult();

                return;
            }

            await firstStreamIsDone.Task;
            await stream.WriteHeadersAsync(Answer, endStream: true);
        });

        await ServeAsync(handler, connection, new RecordingExchangeLog());

        Assert.IsEmpty(Http2TestClient.Frames(connection.WrittenBytes).Where(frame => frame.StreamId == 1).ToList());
        CollectionAssert.AreEqual(Answer, Http2TestClient.Responses(connection.WrittenBytes)[3].HeaderBlocks.Single().ToArray());
        Assert.HasCount(2, refusals);
        Assert.IsTrue(refusals.TrueForAll(refusal => refusal is OperationCanceledException));
    }

    [TestMethod]
    public async Task RequestBodyPieceRead_AfterTheClientsRstStream_GivesTheStreamNoWindowUpdate()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start()[Http2TestClient.Preface.Length..],
                client.Headers(1, Http2TestClient.RequestFields("POST", "/"), endStream: false),
                Http2TestClient.Data(1, "ab", endStream: false),
                Http2TestClient.Frame(new Http2RstStreamFrame(1, Http2ErrorCode.Cancel)),
                Http2TestClient.Frame(PingBehindTheReset)),
        ]);
        var pieces = new List<byte[]?>();
        var handler = new DelegateHandler(async stream =>
        {
            await UntilThePingIsAnsweredAsync(connection);
            pieces.Add(await stream.ReadBodyAsync(CancellationToken.None));
            pieces.Add(await stream.ReadBodyAsync(CancellationToken.None));
        });

        await ServeAsync(handler, connection, new RecordingExchangeLog());

        Assert.HasCount(2, pieces);
        Assert.IsNull(pieces[1]);
        Assert.AreEqual(new Http2WindowUpdateFrame(0, 2), Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2WindowUpdateFrame>().Single());
    }

    [TestMethod]
    public async Task AfterTheServersNoErrorReset_NeitherWindowUpdateNorHeadersFollowAndNoThrowIsNoted()
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection(
        [
            Http2TestClient.Concat(
                Http2TestClient.Start()[Http2TestClient.Preface.Length..],
                client.Headers(1, Http2TestClient.RequestFields("POST", "/"), endStream: false),
                Http2TestClient.Data(1, "ab", endStream: false),
                Http2TestClient.Frame(PingBehindTheReset)),
        ]);
        var log = new RecordingExchangeLog();
        var handler = new DelegateHandler(async stream =>
        {
            await UntilThePingIsAnsweredAsync(connection);
            await stream.ReadBodyAsync(CancellationToken.None);
            // The body counts as arriving until the client's close has been read, so the reset is asked for first.
            await stream.TryWriteLimitRefusalAsync(() => stream.WriteHeadersAsync([new(":status", "413")], endStream: true));
            await stream.ReadBodyAsync(CancellationToken.None);
            await stream.WriteHeadersAsync(Answer, endStream: true);
        });
        var held = new HeldOpenConnection(connection);


        var serving = ServeAsync(handler, held, log);
        await Http2TestClient.WaitUntilAsync(() => Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2RstStreamFrame>().Any());
        held.Close();
        await serving;

        var onTheStream = Http2TestClient.Frames(connection.WrittenBytes).Where(frame => frame.StreamId == 1).ToList();
        Assert.HasCount(2, onTheStream);
        Assert.IsInstanceOfType<Http2HeadersFrame>(onTheStream[0]);
        Assert.AreEqual(Http2ErrorCode.NoError, ((Http2RstStreamFrame)onTheStream[1]).ErrorCode);
        Assert.IsFalse(log.Notes.Any(note => note.Contains("threw", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task FarewellTrailers_AfterTheClientsRstStream_WriteNothingAndThrow()
    {
        var test = NewStream();
        test.ReceiveRstStream();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => test.Stream.WriteFarewellTrailersAsync(Answer));

        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ResetAndFarewellReset_AfterTheClientsRstStream_SendNoRstStreamBack()
    {
        var test = NewStream();
        test.ReceiveRstStream();

        await test.Stream.ResetAsync(Http2ErrorCode.Cancel, "the test");
        await test.Stream.WriteFarewellResetAsync(Http2ErrorCode.Cancel);

        Assert.IsEmpty(test.Resets);
        Assert.IsEmpty(test.Connection.WrittenBytes);
    }

    [TestMethod]
    public async Task AfterTheFarewellReset_NothingElseFollowsItsRstStream()
    {
        var test = NewStream();
        await test.Stream.WriteFarewellResetAsync(Http2ErrorCode.Cancel);

        await test.Stream.WriteFarewellResetAsync(Http2ErrorCode.Cancel);
        await test.Stream.ResetAsync(Http2ErrorCode.Cancel, "the test");
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => test.Stream.WriteFarewellTrailersAsync(Answer));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => test.Stream.WriteHeadersAsync(Answer, endStream: true));

        Assert.IsInstanceOfType<Http2RstStreamFrame>(Http2TestClient.Frames(test.Connection.WrittenBytes).Single());
    }

    private Http2TestStream NewStream() => new(Http2TestStream.Get(), isBodyAnnounced: true, Token);

    private static async Task<Exception?> CaughtAsync(Func<Task> writeAsync)
    {
        try
        {
            await writeAsync();

            return null;
        }
        catch (OperationCanceledException exception)
        {
            return exception;
        }
    }

    private static Task UntilThePingIsAnsweredAsync(InMemoryConnection connection) =>
        Http2TestClient.WaitUntilAsync(() => Http2TestClient.Frames(connection.WrittenBytes).OfType<Http2PingFrame>().Any());

    private Task ServeAsync(IHttp2StreamHandler handler, IConnection connection, IExchangeLog log)
    {
        var context = new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            TimeProvider.System,
            Token);

        return new Http2ConnectionServer(handler, context, connection).ServeAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    private sealed class DelegateHandler(Func<Http2RequestStream, Task> serveAsync) : IHttp2StreamHandler
    {
        public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken) => serveAsync(stream);
    }
}
