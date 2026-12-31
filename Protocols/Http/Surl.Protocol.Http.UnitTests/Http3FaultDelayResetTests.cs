using Surl.Content;
using Surl.Cryptography.Hpke;
using Surl.Http3;
using Surl.HttpServing;
using Surl.ObliviousHttp;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.WebDav;

namespace Surl.Protocol.Http;

/// <summary>
/// A fault rule's delay on an HTTP/3 request stream ends when the client resets the stream with
/// <c>RESET_STREAM</c> or stops it with <c>STOP_SENDING</c> (RFC 9114 section 4.1.1), not when the
/// connection ends (BL-3133, BL-3167); a login being judged is not cut short by either.
/// </summary>
[TestClass]
public sealed class Http3FaultDelayResetTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    // How long a delay the abandonment wrongly cancelled has to show it.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow("GET", false, false, DisplayName = "GET reset")]
    [DataRow("GET", false, true, DisplayName = "GET stopped")]
    [DataRow("PUT", false, false, DisplayName = "PUT reset")]
    [DataRow("PUT", true, false, DisplayName = "PUT whose login is bound to the body")]
    [DataRow("PROPFIND", true, false, DisplayName = "PROPFIND whose login is bound to the body")]
    public async Task ServeAsync_ClientAbandonsAStreamHeldByAFaultDelay_EndsTheHandlerUnanswered(string method, bool isLoginBoundToBody, bool stops)
    {
        using var client = new Http3TestClient();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500 });
        var verdict = new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null, BodyCheck: isLoginBoundToBody ? new AcceptingBodyCheck() : null);
        var writer = Start(client, plan, new FixedSession(verdict));
        await client.OpenAsync(Token);
        if (method == "PROPFIND")
        {
            client.Send(0, [.. client.Request(method, "/file.txt", ("content-length", "4")), .. Http3TestClient.Frame(Http3FrameType.Data, "<a/>"u8.ToArray())], fin: true);
        }
        else
        {
            client.Send(0, client.Request(method, "/upload.txt"), fin: true);
        }

        var handling = await writer.Handling.Task.WaitAsync(Deadline, Token);
        await client.UntilAsync(() => plan.Points.Count == 1, Token);

        if (stops)
        {
            client.StopSending(0);
        }
        else
        {
            client.Reset(0);
        }

        // The clock never advances, so only the abandonment can end the delay.
        await handling.WaitAsync(Deadline, Token);
        await client.UntilNoteAsync("Stream 0: the client abandoned it during a fault rule's hold; nothing was answered.", Token);
        await CloseAndFinishAsync(client);
        Assert.IsEmpty(client.StreamSent(0).Data, "The abandoned stream was answered.");
    }

    [TestMethod]
    public async Task ServeAsync_ClientResetsAStreamWhoseInnerObliviousRequestIsHeldByAFaultDelay_EndsTheHandler()
    {
        using var client = new Http3TestClient();
        var endpoint = new ObliviousGatewayEndpoint(OhttpGatewayKey.Create(1, new SeededOhttpRandom(42)), new SeededOhttpRandom(43), "/gateway");
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500, Path = "/file.txt" });
        var session = new FixedSession(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));
        var writer = Start(client, plan, session, answerer => new ObliviousGatewayHandler(answerer, answerer, endpoint));
        await client.OpenAsync(Token);
        var sealedRequest = new ObliviousGatewayTestClient(endpoint.Key).Seal(ObliviousGatewayTestClient.Get("/file.txt"), HpkeAead.Aes128Gcm);
        client.Send(
            0,
            [.. client.Request("POST", "/gateway", ("content-type", "message/ohttp-req")), .. Http3TestClient.Frame(Http3FrameType.Data, sealedRequest.Message)],
            fin: true);
        var handling = await writer.Handling.Task.WaitAsync(Deadline, Token);
        await client.UntilAsync(() => plan.Points.Any(point => point.Path == "/file.txt"), Token);

        client.Reset(0);

        await handling.WaitAsync(Deadline, Token);
        await CloseAndFinishAsync(client);
        Assert.IsEmpty(client.StreamSent(0).Data, "The abandoned stream was answered.");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "reset")]
    [DataRow(true, DisplayName = "stopped")]
    public async Task ServeAsync_ClientAbandonsAStreamWhileALoginIsBeingRefused_TheDelayStillRuns(bool stops)
    {
        using var client = new Http3TestClient();
        var delayed = new DelayedRefusal(client.Time);
        var writer = Start(client, new ScriptedFaultPlan(), delayed);
        await client.OpenAsync(Token);
        client.Send(0, client.Request("GET", "/file.txt", ("authorization", "Basic YWxpY2U6d3Jvbmc=")), fin: true);
        var judging = await delayed.Judging.Task.WaitAsync(Deadline, Token);
        var handling = await writer.Handling.Task.WaitAsync(Deadline, Token);

        if (stops)
        {
            client.StopSending(0);
        }
        else
        {
            client.Reset(0);
        }

        await Task.WhenAny(judging, Task.Delay(Settle, Token));

        Assert.IsFalse(judging.IsCompleted, "Abandoning the stream ended the refusal delay.");
        client.Time.Advance(DelayedRefusal.Delay);
        await judging.WaitAsync(Deadline, Token);
        await Task.WhenAny(handling, Task.Delay(Deadline, Token));
        Assert.IsTrue(handling.IsCompleted, "The handler did not end.");
        await CloseAndFinishAsync(client);
    }

    // The server's run ends only once the connection does.
    private async Task CloseAndFinishAsync(Http3TestClient client)
    {
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicConnectionCloseFrame(true, 0x100, 0, ReadOnlyMemory<byte>.Empty)));
        await client.FinishAsync(Token).WaitAsync(Deadline, Token);
    }

    private RecordingRequestHandler Start(
        Http3TestClient client, IFaultPlan plan, IHttpAuthenticationSession session, Func<HttpRequestAnswerer, IHttpRequestHandler>? chain = null)
    {
        var context = HttpServerHarness.Context(client.Log, client.Time, Token) with { Faults = plan };
        var fileSystem = new InMemoryContentFileSystem(client.Time);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { AllowUploads = true });
        var answerer = new HttpRequestAnswerer(context, store, session, webDav: new PropfindAnswerer(store));
        var writer = new RecordingRequestHandler(new Http3StreamAnswerWriter(chain?.Invoke(answerer) ?? answerer, context));
        _ = client.Serve(new Http3ConnectionServer(writer, new Http3ServerOptions(), context), client.Time, Token);

        return writer;
    }

    // Hands over the writer's task for the one stream served, so the test sees it end.
    private sealed class RecordingRequestHandler(IHttp3RequestStreamHandler inner) : IHttp3RequestStreamHandler
    {
        public TaskCompletionSource<Task> Handling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ServeRequestStreamAsync(Http3RequestStream stream, CancellationToken cancellationToken)
        {
            var handling = inner.ServeRequestStreamAsync(stream, cancellationToken);
            Handling.SetResult(handling);

            return handling;
        }
    }

    private sealed class AcceptingBodyCheck : IHttpRequestBodyCheck
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeBodyAsync(ReadOnlyMemory<byte> bodySha256, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));
    }

    private sealed class FixedSession(HttpAuthenticationVerdict verdict) : IHttpAuthenticationSession
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(verdict);
    }

    // Refuses after a delay on the test's clock, as the composed session delays a failed login.
    private sealed class DelayedRefusal(TimeProvider clock) : IHttpAuthenticationSession
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);

        public TaskCompletionSource<Task> Judging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            var delay = Task.Delay(Delay, clock, cancellationToken);
            Judging.SetResult(delay);
            await delay;

            return new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null);
        }
    }
}
