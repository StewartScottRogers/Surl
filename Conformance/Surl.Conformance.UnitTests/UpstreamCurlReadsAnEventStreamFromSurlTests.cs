using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build reads a Server-Sent Events stream from a live, in-process <c>surl --sse</c>
/// (ADR-0220; BL-2722). Upstream curl 8.21.0 has no <c>--sse</c>, so a stream is read as a plain body with
/// <c>-N</c> and resumed with <c>-H "Last-Event-ID: ..."</c>. The three cases are the whole stream, a resume after
/// event <c>1</c> that gets only the events after it, and a resume after the last event, which a finite stream
/// answers <c>204</c> (WHATWG HTML 9.2.2 and 9.2.3). Each checks curl's exit code (0), the status, the content type and
/// the body byte for byte against the event file, and the request bytes curl sent, captured on the wire by a forwarding
/// loopback proxy and compared with what ADR-0220 measured on 2026-12-11: <c>GET</c>, <c>Host</c>,
/// <c>User-Agent: curl/8.21.0</c>, <c>Accept: */*</c>, and for a resume exactly one more line, <c>Last-Event-ID</c>.
/// Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlReadsAnEventStreamFromSurlTests
{
    private const string EventFileText = "id: 1\ndata: one\n\nid: 2\ndata: two\n\n";

    private static readonly TimeSpan CurlTimeLimit = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadingTheStreamWithNoLastEventId_ExitsZeroWithTheWholeEventFileAsEventStream()
    {
        await using var stream = await StartStreamAsync();

        var read = await ReadWithCurlAsync(stream.Surl, []);

        AssertAnswer(read, "200", EventFileText);
        Assert.AreEqual(ExpectedRequest(read.ProxyPort), read.RequestSentByCurl);
    }

    [TestMethod]
    public async Task ReadingTheStreamWithLastEventIdOne_ExitsZeroWithOnlyTheEventsAfterOne()
    {
        await using var stream = await StartStreamAsync();

        var read = await ReadWithCurlAsync(stream.Surl, ["-H", "Last-Event-ID: 1"]);

        AssertAnswer(read, "200", "id: 2\ndata: two\n\n");
        Assert.AreEqual(ExpectedRequest(read.ProxyPort, "Last-Event-ID: 1\r\n"), read.RequestSentByCurl);
    }

    [TestMethod]
    public async Task ReadingTheStreamWithTheLastEventIdOfItsLastEvent_ExitsZeroWithNoContent()
    {
        await using var stream = await StartStreamAsync();

        var read = await ReadWithCurlAsync(stream.Surl, ["-H", "Last-Event-ID: 2"]);

        AssertAnswer(read, "204", string.Empty);
        Assert.AreEqual(ExpectedRequest(read.ProxyPort, "Last-Event-ID: 2\r\n"), read.RequestSentByCurl);
    }

    private static string ExpectedRequest(int port, string extraField = "") =>
        $"GET /events HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nUser-Agent: curl/8.21.0\r\nAccept: */*\r\n{extraField}\r\n";

    private static void AssertAnswer(CurlRead read, string status, string expectedBody)
    {
        Assert.AreEqual(0, read.Result.ExitCode, read.Result.StandardError);
        var text = Encoding.UTF8.GetString(read.Result.StandardOutput);
        var separator = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, separator, text);
        var head = text[..separator].Split("\r\n");
        StringAssert.StartsWith(head[0], $"HTTP/1.1 {status}");
        var contentType = head.FirstOrDefault(line => line.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase));
        if (status == "200")
        {
            Assert.AreEqual("Content-Type: text/event-stream", contentType);
        }
        else
        {
            Assert.IsNull(contentType, text);
        }

        Assert.AreEqual(expectedBody, text[(separator + 4)..]);
    }

    private async Task<StartedStream> StartStreamAsync()
    {
        var eventFile = Path.Combine(Path.GetTempPath(), $"surl-sse-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(eventFile, EventFileText, TestContext.CancellationToken);
        try
        {
            var surl = await SurlOnLoopback.StartInMemoryAsync(
                "http", ["--sse", $"/events={eventFile}"], TestContext.CancellationToken);

            return new StartedStream(surl, eventFile);
        }
        catch
        {
            File.Delete(eventFile);
            throw;
        }
    }

    private async Task<CurlRead> ReadWithCurlAsync(SurlOnLoopback surl, string[] extraArguments)
    {
        using var capture = new RequestCapturingProxy(surl.BaseUrl.Port);
        var proxyPort = capture.Port;
        var work = capture.RunAsync(TestContext.CancellationToken);

        var result = await PinnedUpstreamCurl.RunAsync(
            TestContext,
            ["-sS", "-N", "-i", "--max-time", CurlTimeLimit.TotalSeconds.ToString("0"), .. extraArguments, $"http://127.0.0.1:{proxyPort}/events"]);

        await work.WaitAsync(CurlTimeLimit, TestContext.CancellationToken);

        return new CurlRead(result, capture.RequestText, proxyPort);
    }

    private sealed record CurlRead(UpstreamCurlRunResult Result, string RequestSentByCurl, int ProxyPort);

    private sealed class StartedStream(SurlOnLoopback surl, string eventFile) : IAsyncDisposable
    {
        public SurlOnLoopback Surl => surl;

        public async ValueTask DisposeAsync()
        {
            await surl.DisposeAsync();
            File.Delete(eventFile);
        }
    }

    /// <summary>
    /// One loopback listener that forwards the one connection it accepts to surl and keeps the bytes the client sent.
    /// </summary>
    private sealed class RequestCapturingProxy : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly int surlPort;
        private readonly MemoryStream fromClient = new();

        public RequestCapturingProxy(int surlPort)
        {
            this.surlPort = surlPort;
            listener.Start();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public string RequestText => Encoding.Latin1.GetString(fromClient.ToArray());

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken);
            using var upstream = new TcpClient();
            await upstream.ConnectAsync(IPAddress.Loopback, surlPort, cancellationToken);
            var clientStream = client.GetStream();
            var upstreamStream = upstream.GetStream();

            var requests = PumpAsync(clientStream, upstreamStream, fromClient, cancellationToken);
            var answers = PumpAsync(upstreamStream, clientStream, null, cancellationToken);
            await Task.WhenAny(requests, answers);
        }

        public void Dispose() => listener.Stop();

        private static async Task PumpAsync(Stream from, Stream to, MemoryStream? keep, CancellationToken cancellationToken)
        {
            var buffer = new byte[4096];
            try
            {
                int count;
                while ((count = await from.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    keep?.Write(buffer, 0, count);
                    await to.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    await to.FlushAsync(cancellationToken);
                }
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // The other end closed the connection: the exchange is over.
            }
        }
    }
}
