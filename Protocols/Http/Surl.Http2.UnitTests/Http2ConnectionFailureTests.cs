using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// A connection that fails with an <see cref="IOException"/> ends every stream handler, as a
/// cancelled one does, before the failure leaves the server.
/// </summary>
[TestClass]
public sealed class Http2ConnectionFailureTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ReadFailingHalfWayThroughAnUpload_EndsTheHandlerWithTheBodyAbandoned()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, endStream: false), Http2TestClient.Data(1, "half", endStream: false));
        var handler = new UploadHandler();
        var connection = new ReadFailingConnection(request, handler.ReadAPiece.Task);

        await Assert.ThrowsExactlyAsync<IOException>(() => Server(handler, connection).ServeAsync());

        Assert.IsTrue(handler.Ended.Task.IsCompletedSuccessfully, "The handler was left waiting for the body.");
        Assert.IsTrue(await handler.Ended.Task, "The body was not abandoned.");
    }

    // The server writes its SETTINGS and its acknowledgement of the client's; the PING's answer fails.
    [TestMethod]
    public async Task ServeAsync_WritingAReplyFrameFailing_EndsTheHandlerWithTheBodyAbandoned()
    {
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Settings(), client.Get(1, endStream: false), Http2TestClient.Frame(new Http2PingFrame(false, 0)));
        var handler = new UploadHandler();
        var connection = new ResetAfterWritesConnection(request, writesThatComplete: 2);

        await Assert.ThrowsExactlyAsync<IOException>(() => Server(handler, connection).ServeAsync());

        Assert.IsTrue(handler.Ended.Task.IsCompletedSuccessfully, "The handler was left waiting for the body.");
        Assert.IsTrue(await handler.Ended.Task, "The body was not abandoned.");
    }

    private Http2ConnectionServer Server(IHttp2StreamHandler handler, IConnection connection) => new(
        handler,
        new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            TimeProvider.System,
            TestContext.CancellationToken),
        connection);

    // Reads the request body to its end; Ended says whether the body had ended early.
    private sealed class UploadHandler : IHttp2StreamHandler
    {
        public TaskCompletionSource ReadAPiece { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> Ended { get; } = new();

        public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            try
            {
                while (await stream.ReadBodyAsync(cancellationToken) is not null)
                {
                    ReadAPiece.TrySetResult();
                }
            }
            finally
            {
                Ended.TrySetResult(stream.HasRequestBodyEndedEarly);
            }
        }
    }
}
