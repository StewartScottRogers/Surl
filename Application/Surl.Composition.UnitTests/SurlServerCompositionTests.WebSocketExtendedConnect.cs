using System.Text;

namespace Surl.Composition;

/// <summary>
/// <c>--ws-extended-connect h2</c> as <c>surl</c> composes it (ADR-0227 decision 3, BL-2881): a <c>ws</c> listener serves an HTTP/2
/// connection whose first bytes are the client preface, and says so in <c>SETTINGS</c>; without the option nothing changes.
/// Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    // RFC 9113 section 3.4 client preface, then an empty SETTINGS frame.
    private static readonly byte[] Http2PrefaceAndEmptySettings =
        [.. Encoding.ASCII.GetBytes("PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n"), 0, 0, 0, 4, 0, 0, 0, 0, 0];

    // RFC 8441 section 3: SETTINGS_ENABLE_CONNECT_PROTOCOL (0x8) with value 1.
    private static readonly byte[] EnableConnectProtocolSetting = [0, 8, 0, 0, 0, 1];

    private async Task<byte[]> WsReplyToHttp2PrefaceAsync(params string[] options)
    {
        var connection = new FakeConnection(Http2PrefaceAndEmptySettings);
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["ws"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "ws://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return connection.WrittenBytes;
    }

    [TestMethod]
    public async Task ComposeAsync_WsExtendedConnectH2_ServesAnHttp2PrefaceAndEnablesConnectProtocol()
    {
        var reply = await WsReplyToHttp2PrefaceAsync("--ws-extended-connect", "h2");

        Assert.IsGreaterThanOrEqualTo(0, reply.AsSpan().IndexOf(EnableConnectProtocolSetting), "no SETTINGS_ENABLE_CONNECT_PROTOCOL");
    }

    [TestMethod]
    public async Task ComposeAsync_WsWithoutExtendedConnect_DoesNotLookForAnHttp2Preface()
    {
        var reply = await WsReplyToHttp2PrefaceAsync();

        Assert.AreEqual(-1, reply.AsSpan().IndexOf(EnableConnectProtocolSetting));
        StringAssert.StartsWith(Encoding.ASCII.GetString(reply), "HTTP/1.1 ");
    }
}
