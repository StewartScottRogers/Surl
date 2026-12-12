using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--sse</c> reaching the composed HTTP server and HTTP/3 server through their one shared set of event streams (ADR-0220,
/// BL-2718), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string EventsRequest = "GET /events HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task ComposeAsync_HttpWithSse_ServesTheFileAsAnEventStream()
    {
        var reply = await ReplyToOneEventStreamRequestAsync(EventsRequest, "--sse", "/events=events.txt");

        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, "Content-Type: text/event-stream");
        StringAssert.Contains(reply, "id: 1\ndata: one\n\n");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutSse_AnswersTheStreamPathAsAnyMissingFile()
    {
        var reply = await ReplyToOneEventStreamRequestAsync(EventsRequest);

        StringAssert.StartsWith(reply, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithSse_ServesTheFileAsAnEventStream()
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--sse", "/events=events.txt", "--allow-anonymous", "--self-signed", "--http3", "https://127.0.0.1:0"),
            seams.Seams with { ReadStartFile = ReadEventFile },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync("/events", patience.Token);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        CollectionAssert.Contains(fields.Select(field => $"{field.Name}: {field.Value}").ToList(), "content-type: text/event-stream");
    }

    [TestMethod]
    public async Task ComposeAsync_SseFileThatCannotBeRead_RefusesWithCouldNotReadFile()
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--sse", "/events=gone.txt", "--allow-anonymous", "http://127.0.0.1:0/"),
            seams.Seams with { ReadStartFile = _ => throw new FileNotFoundException() },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure?.ExitCode);
        Assert.AreEqual("(37) Could not read event stream file gone.txt", start.Failure?.Lines.Single());
    }

    [TestMethod]
    public async Task ComposeAsync_SseFileMissingFromDiskWithNoReadSeam_RefusesWithCouldNotReadFile()
    {
        var missing = $"surl-test-missing-{Guid.NewGuid():N}.txt";
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--sse", $"/events={missing}", "--allow-anonymous", "http://127.0.0.1:0/"),
            seams.Seams with { ReadStartFile = null },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure?.ExitCode);
    }

    [TestMethod]
    public async Task ComposeAsync_SseFileWithAnUnfinishedLastEvent_RefusesWithFailedInit()
    {
        var seams = new StartTestSeams(new FakeListenerFactory());
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--sse", "/events=events.txt", "--allow-anonymous", "http://127.0.0.1:0/"),
            seams.Seams with { ReadStartFile = _ => "data: one\n"u8.ToArray() },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure?.ExitCode);
        Assert.AreEqual(
            "(2) option --sse: events.txt: line 1: the last event is not followed by a blank line", start.Failure?.Lines.Single());
    }

    private static byte[] ReadEventFile(string path) =>
        path == "events.txt" ? "retry: 500\n\nid: 1\ndata: one\n\n"u8.ToArray() : throw new FileNotFoundException(path);

    private async Task<string> ReplyToOneEventStreamRequestAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider(), ReadStartFile = ReadEventFile },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }
}
