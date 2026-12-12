using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// The farewell <c>DATA</c> write (ADR-0116 amendment 2, BL-2877): one last frame ending the stream when
/// the windows hold it, nothing written when they do not, before the connection's <c>GOAWAY</c>.
/// </summary>
[TestClass]
public sealed class Http2FarewellDataTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task TryWriteFarewellDataAsync_WindowsHoldIt_WritesOneEndingDataFrameBeforeTheGoAway()
    {
        var (written, wrote) = await ShutDownAsync(new byte[] { 1, 2, 3 }, Http2TestClient.Settings());

        Assert.IsTrue(wrote);
        var frames = Http2TestClient.Frames(written);
        Assert.IsTrue(frames[^2] is Http2DataFrame { StreamId: 1, EndStream: true, Data: [1, 2, 3] });
        Assert.IsTrue(frames[^1] is Http2GoAwayFrame { ErrorCode: Http2ErrorCode.NoError });
    }

    [TestMethod]
    public async Task TryWriteFarewellDataAsync_StreamWindowTooSmall_WritesNothing()
    {
        var (written, wrote) = await ShutDownAsync(new byte[] { 1, 2, 3 }, Http2TestClient.Settings(new Http2Setting(Http2SettingIdentifier.InitialWindowSize, 2)));

        Assert.IsFalse(wrote);
        Assert.IsFalse(Http2TestClient.Frames(written).OfType<Http2DataFrame>().Any());
    }

    [TestMethod]
    public async Task TryWriteFarewellDataAsync_EmptyOrPastOneFrame_WritesNothing()
    {
        var (_, wroteEmpty) = await ShutDownAsync([], Http2TestClient.Settings());
        var (_, wroteLarge) = await ShutDownAsync(new byte[Http2FrameWriter.MaxPayloadLength + 1], Http2TestClient.Settings());

        Assert.IsFalse(wroteEmpty);
        Assert.IsFalse(wroteLarge);
    }

    private async Task<(byte[] Written, bool Wrote)> ShutDownAsync(byte[] data, byte[] settings)
    {
        var client = new Http2TestClient();
        var connection = new InMemoryConnection([Http2TestClient.Concat(settings, client.Get(1, endStream: false))], peerHalfClosesWhenExhausted: false);
        var handler = new FarewellDataHandler(data);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var context = new ExchangeContext(
            1,
            new ListenUrl("http", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            TimeProvider.System,
            shutdown.Token)
        {
            ShutdownToken = shutdown.Token,
        };
        var serving = new Http2ConnectionServer(handler, context, connection).ServeAsync();

        await handler.Waiting.Task.WaitAsync(TestContext.CancellationToken);
        await shutdown.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);

        return (connection.WrittenBytes, handler.Wrote);
    }

    private sealed class FarewellDataHandler(byte[] data) : IHttp2StreamHandler
    {
        public TaskCompletionSource Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Wrote { get; private set; }

        public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
        {
            var reading = stream.ReadBodyAsync(cancellationToken);
            Waiting.SetResult();
            try
            {
                while (await reading is not null)
                {
                    reading = stream.ReadBodyAsync(cancellationToken);
                }
            }
            catch (OperationCanceledException) when (stream.IsExchangeCancelled)
            {
                Wrote = await stream.TryWriteFarewellDataAsync(data);
            }
        }
    }
}
