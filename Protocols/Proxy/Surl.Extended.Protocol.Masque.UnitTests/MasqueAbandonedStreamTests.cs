using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>A client that abandons its CONNECT stream ends a fault rule's delay on it, and nothing else: a login being judged goes on.</summary>
[TestClass]
public sealed class MasqueAbandonedStreamTests
{
    private const string AbandonedNote = "The client abandoned the stream during a fault rule's hold.";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static ScriptedFaultPlan DelayPlan() =>
        new(new FaultRule("f1", FaultKind.Delay) { Scheme = "masque", Stage = FaultStage.Command, Command = "CONNECT", DelayMilliseconds = 500_000 });

    // The hold is on a clock nobody advances, so only the client's abandoning the stream can end it.
    [TestMethod]
    [DataRow(UnitTestMasque.UdpPath, "connect-udp", false, DisplayName = "connect-udp, RESET_STREAM")]
    [DataRow(UnitTestMasque.UdpPath, "connect-udp", true, DisplayName = "connect-udp, STOP_SENDING")]
    [DataRow(UnitTestMasque.IpPath, "connect-ip", false, DisplayName = "connect-ip, RESET_STREAM")]
    public async Task ClientAbandonsADelayedConnect_EndsTheHandlerWithNothingSentAndNoFlowOpened(string path, string protocol, bool stopsSending)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(client, Token, faults: DelayPlan());
        client.Send(0, UnitTestMasque.Connect(client, path, protocol));
        await UntilNoteAsync(client, server, "CONNECT held for 500 s by fault rule f1.");

        if (stopsSending)
        {
            client.StopSending(0);
        }
        else
        {
            client.Reset(0);
        }

        await UntilNoteAsync(client, server, AbandonedNote);

        Assert.IsEmpty(client.StreamSent(0).Data);
        Assert.IsEmpty(server.Origin.Requests);
        Assert.IsEmpty(server.Tunnels);
    }

    [TestMethod]
    public async Task ExchangeIsCancelledDuringADelayedConnect_IsNotTakenForTheClientAbandoningIt()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var server = await UnitTestMasque.StartAsync(client, Token, faults: DelayPlan(), exchangeToken: exchange.Token);
        client.Send(0, UnitTestMasque.Connect(client));
        await UntilNoteAsync(client, server, "CONNECT held for 500 s by fault rule f1.");

        await exchange.CancelAsync();
        await client.UntilAsync(() => client.CloseCode is not null || client.HasEnded(0), Token).WaitAsync(Patience, Token);

        Assert.DoesNotContain(AbandonedNote, server.Log.Notes);
    }

    [TestMethod]
    public async Task ClientResetsAStreamWhoseLoginIsBeingJudged_DoesNotCancelTheLogin()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var login = new HeldAuthentication();
        var server = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: login, faults: DelayPlan());
        client.Send(0, UnitTestMasque.Connect(client));
        await login.Started.Task.WaitAsync(Patience, Token);

        client.Reset(0);
        client.Send(4, UnitTestMasque.Connect(client, protocol: "other"));
        await client.UntilAsync(() => client.HasEnded(4), Token).WaitAsync(Patience, Token);

        Assert.IsFalse(login.Token.IsCancellationRequested);
        login.Verdict.SetResult(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null));
        await UntilNoteAsync(client, server, "CONNECT-UDP 0 was answered 403.");
    }

    private Task UntilNoteAsync(Http3TestQuicClient client, MasqueTestServer server, string note) =>
        client.UntilAsync(() => server.Log.Notes.Contains(note), Token).WaitAsync(Patience, Token);

    private sealed class HeldAuthentication : IAuthenticationPolicy, IHttpAuthenticationSession
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<HttpAuthenticationVerdict> Verdict { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The proxy judges HTTP requests only.");

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

        public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
        {
            Token = cancellationToken;
            Started.TrySetResult();

            return await Verdict.Task.WaitAsync(cancellationToken);
        }
    }
}
