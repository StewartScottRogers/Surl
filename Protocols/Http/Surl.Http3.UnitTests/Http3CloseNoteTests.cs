using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// The exchange log of an HTTP/3 connection that ends around the server's own close: it says the
/// server closed the connection only when <c>CONNECTION_CLOSE</c> was sent, and otherwise what
/// became of the connection.
/// </summary>
[TestClass]
public sealed class Http3CloseNoteTests
{
    private const string Reason = "the test broke a rule";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow(true, 0x100UL, "", "The client closed the HTTP/3 connection with H3_NO_ERROR.", DisplayName = "H3_NO_ERROR")]
    [DataRow(true, 0x102UL, "", "The client closed the HTTP/3 connection with the error InternalError.", DisplayName = "an HTTP/3 error")]
    [DataRow(true, 0x21UL, "gone\r\n\\\u00e9\u007f\u0001", "The client closed the HTTP/3 connection with the error 0x21, giving the reason \"gone\\r\\n\\x5C\\xC3\\xA9\\x7F\\x01\".", DisplayName = "an unnamed error with a reason")]
    [DataRow(false, 0x00UL, "", "The client closed the QUIC connection with NO_ERROR.", DisplayName = "QUIC NO_ERROR")]
    [DataRow(false, 0x0aUL, "bad", "The client closed the QUIC connection with transport error 0xa, giving the reason \"bad\".", DisplayName = "a QUIC error")]
    public async Task ServeAsync_ClientClosingTheConnection_NotesTheClientsClose(bool isApplicationError, ulong code, string reason, string note)
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.SendConnectionClose(isApplicationError, code, Encoding.UTF8.GetBytes(reason));

        await run.UntilNotedAsync(note);
        await run.UntilServedAsync();
        Assert.IsFalse(run.Notes.Any(noted => noted.Contains("idle", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ClientBreakingAQuicRule_NotesThatSurlClosedForItAndWhy()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.Client.Flow.DeliverFromClient(run.Client.Quic.SealOneRtt(new QuicHandshakeDoneFrame()));

        await run.UntilNotedAsync("surl closed the QUIC connection with transport error 0xa (ProtocolViolation): A client sends no NEW_TOKEN or HANDSHAKE_DONE, and the server's only connection ID is in use (RFC 9000 sections 19.7, 19.16 and 19.20).");
        await run.UntilServedAsync();
        Assert.IsFalse(run.Notes.Any(noted => noted.Contains("client closed", StringComparison.Ordinal) || noted.Contains("idle", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ClientBreakingATlsRule_NotesTheTlsAlertAndWhy()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.Client.Flow.DeliverFromClient(run.Client.Quic.SealOneRtt(new QuicCryptoFrame(0, new byte[] { 4, 0, 0, 0 })));

        await run.UntilNotedAsync("surl closed the QUIC connection on the TLS alert UnexpectedMessage (10), transport error 0x10a: A QUIC client sends no handshake message at the 1-RTT level (RFC 9001 section 4.1.3).");
        await run.UntilServedAsync();
    }

    [TestMethod]
    public async Task ServeAsync_ClientGivingALongReason_NotesItsFirstBytesAndItsLength()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.SendConnectionClose(true, 0x100, Encoding.ASCII.GetBytes(new string('a', 256) + new string('b', 44)));

        await run.UntilNotedAsync($"The client closed the HTTP/3 connection with H3_NO_ERROR, giving the reason \"{new string('a', 256)}\" (the first 256 of its 300 bytes).");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionIdlePastTheQuicIdleTimeout_NotesTheDiscardAndNoClientClose()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        await run.UntilServedAsync();

        CollectionAssert.Contains(run.Notes, "The connection was idle past the QUIC idle timeout and was discarded without a close.");
        Assert.IsFalse(run.Notes.Any(noted => noted.Contains("client closed", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionTheServerClosedForAnError_NotesNeitherAClientCloseNorAnIdleDiscard()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.FailTheRequest.SetResult();
        await run.UntilNotedAsync($"{Reason}; closed the HTTP/3 connection with InternalError.");
        await run.UntilServedAsync();

        Assert.IsFalse(run.Notes.Any(noted => noted.Contains("idle", StringComparison.Ordinal) || noted.Contains("client closed", StringComparison.Ordinal)), string.Join('\n', run.Notes));
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionEndingBeforeTheErrorClose_NotesNoCloseOfItsOwn()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        await run.EndTheConnectionWithTheLoopHeldAsync();
        run.FailTheRequest.SetResult();

        await run.UntilNotedAsync($"{Reason}; the connection ended before the server could close it with InternalError.");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionEndingBeforeTheCloseAfterTheShutdownGrace_NotesNoCloseOfItsOwn()
    {
        using var run = new Run(Token, shutdownGrace: TimeSpan.FromHours(1));
        await run.OpenWithAWaitingRequestAsync();
        await run.Exchange.CancelAsync();
        await run.Client.UntilAsync(
            () => Convert.ToHexString(run.Client.StreamSent(Http3TestQuicClient.ServerControlStreamId).Data).EndsWith("070104", StringComparison.Ordinal),
            Token);

        await run.EndTheConnectionWithTheLoopHeldAsync();
        run.ExchangeClock.Advance(TimeSpan.FromHours(1));

        await run.UntilNotedAsync("The exchange was cancelled; sent GOAWAY 4, and the connection ended before the server could close it.");
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionEndingAsTheShutdownGoAwayIsSent_NotesNoCloseOfItsOwn()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        run.Flow.CutAfterNextSend();
        await run.Exchange.CancelAsync();

        await run.UntilNotedAsync("The exchange was cancelled; sent GOAWAY 4, and the connection ended before the server could close it.");
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledOnAnEndedConnection_NotesThatNothingMoreWasSent()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();

        await run.EndTheConnectionWithTheLoopHeldAsync();
        await run.Exchange.CancelAsync();

        await run.UntilNotedAsync("The exchange was cancelled after the connection had ended; the server sent nothing more.");
    }

    [TestMethod]
    public async Task ServeAsync_ErrorCloseThatCannotBeSent_NotesThatTheConnectionFailedAndThrows()
    {
        using var run = new Run(Token, shutdownGrace: null);
        await run.OpenWithAWaitingRequestAsync();
        run.Flow.FailsClosingSends = true;

        run.FailTheRequest.SetResult();

        await run.UntilNotedAsync($"{Reason}; the connection failed before the server could close it with InternalError.");
        await Assert.ThrowsExactlyAsync<IOException>(() => run.UntilServedAsync());
    }

    // One HTTP/3 connection on a flow the test interrupts, serving one request that waits to be failed.
    private sealed class Run : IDisposable
    {
        private readonly CancellationToken token;
        private readonly ManualTimeProvider quicClock = UnitTestExtendedConnect.NewClock();
        private readonly TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly UnitTestNoteLog log = new();
        private readonly Task serving;
        private QuicApplicationConnection? connection;

        public Run(CancellationToken token, TimeSpan? shutdownGrace)
        {
            this.token = token;
            Exchange = CancellationTokenSource.CreateLinkedTokenSource(token);
            Flow = new UnitTestInterruptibleDatagramFlow(Client.Flow);
            var context = new ExchangeContext(
                1,
                new ListenUrl("https", "127.0.0.1", 18050).WithBoundPort(18050),
                new IPEndPoint(IPAddress.Loopback, 18050),
                new IPEndPoint(IPAddress.Loopback, 50000),
                log,
                ExchangeClock,
                Exchange.Token);
            var handler = new UnitTestRequestStreamHandler(async (_, cancellationToken) =>
            {
                waiting.SetResult();
                await FailTheRequest.Task.WaitAsync(cancellationToken);
                throw new Http3ConnectionException(Http3ErrorCode.InternalError, Reason);
            });
            var server = new Http3ConnectionServer(handler, new Http3ServerOptions { ShutdownGrace = shutdownGrace }, context);
            var options = new QuicServerConnectionOptions { CertificateChain = [Client.SelfSignedCertificate()], CertificateKey = Client.Key };
            serving = new QuicDatagramFlowServer(options, new CapturingApplicationProtocol(this, server), quicClock, RandomNumberGenerator.Create())
                .ServeAsync(Flow, token);
        }

        public Http3TestQuicClient Client { get; } = new();

        public UnitTestInterruptibleDatagramFlow Flow { get; }

        public CancellationTokenSource Exchange { get; }

        public ManualTimeProvider ExchangeClock { get; } = UnitTestExtendedConnect.NewClock();

        public TaskCompletionSource FailTheRequest { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OpenWithAWaitingRequestAsync()
        {
            await Client.OpenAsync(token);
            Client.Send(0, Client.Request("GET", "/"), fin: true);
            await Client.UntilAsync(() => waiting.Task.IsCompleted, token);
        }

        // The connection is closed while the server's loop is held, so nothing has told the server it ended.
        public async Task EndTheConnectionWithTheLoopHeldAsync()
        {
            Flow.HoldNextReceive();
            Client.Flow.DeliverFromClient(Client.Quic.SealOneRtt(new QuicPingFrame()));
            await Client.UntilAsync(() => Flow.Held.IsCompleted, token);
            Assert.IsTrue(await connection!.CloseAsync(0x1234, token));
            Assert.IsFalse(connection.Ended.IsCancellationRequested);
        }

        public string[] Notes => log.Notes;

        public void SendConnectionClose(bool isApplicationError, ulong code, byte[] reason) =>
            Client.Flow.DeliverFromClient(Client.Quic.SealOneRtt(new QuicConnectionCloseFrame(isApplicationError, code, 0, reason)));

        public async Task UntilNotedAsync(string note)
        {
            await Client.UntilAsync(() => log.Notes.Any(noted => noted.StartsWith(note[..20], StringComparison.Ordinal)), token);
            CollectionAssert.Contains(log.Notes, note, string.Join('\n', log.Notes));
        }

        // Lets the server's loop run again and moves its clock past the closing state.
        public async Task UntilServedAsync()
        {
            Flow.Release();
            await Client.UntilAsync(
                () =>
                {
                    quicClock.Advance(TimeSpan.FromMinutes(1));
                    return serving.IsCompleted;
                },
                token);
            await serving;
        }

        public void Dispose()
        {
            // A held loop is let go, so it does not keep its thread.
            Flow.Release();
            Exchange.Cancel();
            Exchange.Dispose();
            Client.Dispose();
        }

        private sealed class CapturingApplicationProtocol(Run run, IQuicApplicationProtocol inner) : IQuicApplicationProtocol
        {
            public Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
            {
                run.connection = connection;
                return inner.ServeAsync(connection, cancellationToken);
            }
        }
    }

    private sealed class UnitTestNoteLog : IExchangeLog
    {
        private readonly ConcurrentQueue<string> notes = new();

        public string[] Notes => [.. notes];

        public void BytesReceived(ReadOnlySpan<byte> bytes)
        {
        }

        public void BytesSent(ReadOnlySpan<byte> bytes)
        {
        }

        public void Note(string text) => notes.Enqueue(text);
    }
}
