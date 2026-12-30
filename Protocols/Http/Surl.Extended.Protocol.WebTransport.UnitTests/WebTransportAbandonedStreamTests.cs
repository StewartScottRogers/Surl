using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>A client that abandons its CONNECT stream ends a fault rule's delay on it, and nothing else: a login being judged goes on.</summary>
[TestClass]
public sealed class WebTransportAbandonedStreamTests
{
    private const string AbandonedNote = "The client abandoned the stream during a fault rule's hold.";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ScriptedFaultPlan DelayPlan() =>
        new(new FaultRule("f1", FaultKind.Delay) { Scheme = "webtransport", Command = "CONNECT", DelayMilliseconds = 500_000 });

    // The hold is on a clock nobody advances, so only the client's abandoning the stream can end it.
    [TestMethod]
    [DataRow(false, DisplayName = "RESET_STREAM")]
    [DataRow(true, DisplayName = "STOP_SENDING")]
    public async Task ClientAbandonsADelayedConnect_EndsTheHandlerWithNothingSentOnTheStream(bool stopsSending)
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, faults: DelayPlan());
        client.Send(0, UnitTestWebTransport.Connect(client));
        await UnitTestWebTransport.WaitForNoteAsync(log, "CONNECT held for 500 s by fault rule f1.", Token);

        if (stopsSending)
        {
            client.StopSending(0);
        }
        else
        {
            client.Reset(0);
        }

        await UnitTestWebTransport.WaitForNoteAsync(log, AbandonedNote, Token);

        Assert.IsEmpty(client.StreamSent(0).Data);
    }

    [TestMethod]
    public async Task ExchangeIsCancelledDuringADelayedConnect_IsNotTakenForTheClientAbandoningIt()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, faults: DelayPlan(), exchangeToken: exchange.Token);
        client.Send(0, UnitTestWebTransport.Connect(client));
        await UnitTestWebTransport.WaitForNoteAsync(log, "CONNECT held for 500 s by fault rule f1.", Token);

        await exchange.CancelAsync();
        await client.UntilAsync(() => client.CloseCode is not null || client.HasEnded(0), Token).WaitAsync(Patience, Token);

        Assert.DoesNotContain(AbandonedNote, log.Notes);
    }

    [TestMethod]
    public async Task ClientResetsAStreamWhoseLoginIsBeingJudged_DoesNotCancelTheLogin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var login = new HeldAuthentication();
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: login, faults: DelayPlan());
        client.Send(0, UnitTestWebTransport.Connect(client));
        await login.Started.Task.WaitAsync(Patience, Token);

        client.Reset(0);
        client.Send(4, client.Headers((":method", "CONNECT"), (":protocol", "other"), (":scheme", "https"), (":authority", "127.0.0.1:18050"), (":path", "/")));
        await client.UntilAsync(() => client.HasEnded(4), Token).WaitAsync(Patience, Token);

        Assert.IsFalse(login.Token.IsCancellationRequested);
        login.Verdict.SetResult(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null));
        await UnitTestWebTransport.WaitForNoteAsync(log, "WebTransport CONNECT 0 to /echo was answered 403.", Token);
    }

    private sealed class HeldAuthentication : IAuthenticationPolicy, IHttpAuthenticationSession
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<HttpAuthenticationVerdict> Verdict { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new NotSupportedException("WebTransport judges HTTP requests only.");

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            Started.TrySetResult();

            return await Verdict.Task.WaitAsync(cancellationToken);
        }
    }
}
