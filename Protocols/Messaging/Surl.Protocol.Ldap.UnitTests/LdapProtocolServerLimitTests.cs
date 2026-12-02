using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ldap.LdapRequestBytes;
using static Surl.Protocol.Ldap.LdapServerExchange;

namespace Surl.Protocol.Ldap;

/// <summary>
/// ADR-0072 decision 6's limits: <c>--max-message</c>, the head timeout, the idle timeout and
/// maximum duration the engine cancels for, shutdown, and the Notice of Disconnection's write
/// deadline. And ADR-0006 Amendment 6's: the first message has the time the first head clock has
/// left, and the <c>StartTLS</c> handshake a head timeout of its own.
/// </summary>
[TestClass]
public sealed class LdapProtocolServerLimitTests
{
    private const string FirstMessageTimedOutNote = "The first message was not complete within the head timeout; closed with no reply.";

    private const string StartTlsAccepted = "#1 extendedResponse success [10] 1.3.6.1.4.1.1466.20037";

    private static readonly TimeSpan ShortHeadTimeout = TimeSpan.FromSeconds(10);

    // How long before the exchange's first read the first head clock started.
    private static readonly TimeSpan StartAge = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);

    private static readonly ExchangeLimits ShortHeadTimeoutLimits = ExchangeLimits.Default with { HeadTimeout = ShortHeadTimeout };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_RecordedBindPastMaxMessage_IsRefusedByItsLengthBeforeItsBodyIsRead()
    {
        var bind = RecordedFixture.ReadRequestMessages("simple-bind-base-search")[0];
        var connection = new ReadCountingConnection(new InMemoryConnection([bind]));
        var inner = connection;
        var log = new RecordingExchangeLog();
        var limits = ExchangeLimits.Default with { MaxMessageBytes = bind.Length - 1 };
        var policy = new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted);

        await Server(policy).ServeAsync(connection, Context(TestContext.CancellationToken, limits: limits, log: log));

        Assert.AreEqual(6, inner.BytesRead);
        Assert.IsEmpty(policy.Logins);
        CollectionAssert.AreEqual(
            new[] { $"LDAP Notice of Disconnection: protocolError: a message of 33 bytes is past --max-message 32" },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_RecordedBindPastMaxMessage_SendsTheNoticeOfDisconnection()
    {
        var bind = RecordedFixture.ReadRequestMessages("simple-bind-base-search")[0];
        var connection = new InMemoryConnection([bind]);
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 20 };

        await Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(TestContext.CancellationToken, limits: limits));

        Assert.AreEqual(
            "#0 extendedResponse protocolError \"a message of 33 bytes is past --max-message 20\" [10] 1.3.6.1.4.1.1466.20036",
            LdapResponseTranscript.Of(connection.WrittenBytes).Single());
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_FirstMessageNotWholeWithinTheHeadTimeout_ClosesWithNothingSent()
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(TestContext.CancellationToken, time, log: log));
        time.Advance(ExchangeLimits.Default.HeadTimeout);
        await serving;

        Assert.IsEmpty(connection.WrittenBytes);
        CollectionAssert.AreEqual(new[] { "The first message was not complete within the head timeout; closed with no reply." }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadClockStartedEarlier_TheIncompleteFirstMessageHasOnlyTheTimeLeft()
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([Hex("3005")], peerHalfClosesWhenExhausted: false);
        var start = time.GetTimestamp();
        time.Advance(StartAge);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted))
            .ServeAsync(connection, Context(TestContext.CancellationToken, time, ShortHeadTimeoutLimits, log, firstHeadClockStartTimestamp: start));
        time.Advance(ShortHeadTimeout - StartAge - OneTick);
        var timersOneTickEarly = time.PendingTimerCount;
        time.Advance(OneTick);
        // Asserted before the await: a timer still pending here would leave the exchange waiting for ever.
        Assert.AreEqual(0, time.PendingTimerCount);
        await serving;

        Assert.AreEqual(1, timersOneTickEarly);
        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        CollectionAssert.AreEqual(new[] { FirstMessageTimedOutNote }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_FirstHeadClockAlreadyRunOut_ClosesAtOnceWithNothingSent()
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var start = time.GetTimestamp();
        time.Advance(ShortHeadTimeout + OneTick);

        await Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted))
            .ServeAsync(connection, Context(TestContext.CancellationToken, time, ShortHeadTimeoutLimits, log, firstHeadClockStartTimestamp: start));

        Assert.IsEmpty(connection.WrittenBytes);
        CollectionAssert.AreEqual(new[] { FirstMessageTimedOutNote }, log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_InfiniteHeadTimeoutWithAFirstHeadClockStart_NeverTimesOut()
    {
        using var exchange = new CancellationTokenSource();
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };
        var start = time.GetTimestamp();
        time.Advance(StartAge);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted))
            .ServeAsync(connection, Context(exchange.Token, time, limits, log, firstHeadClockStartTimestamp: start));
        var timersWaiting = time.PendingTimerCount;
        time.Advance(TimeSpan.FromDays(365));
        var openAYearLater = !serving.IsCompleted;
        await exchange.CancelAsync();
        await serving;

        Assert.IsTrue(openAYearLater);
        Assert.AreEqual(0, timersWaiting);
        Assert.AreEqual("LDAP Notice of Disconnection: unavailable: idle timeout or maximum duration", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_StalledStartTlsHandshake_EndsOneHeadTimeoutAfterTheUpgradeCallWithNothingMoreWritten()
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var inner = new InMemoryConnection([StartTls(1)]);
        var connection = new StalledUpgradeConnection(inner);
        var start = time.GetTimestamp();
        time.Advance(StartAge);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted), isTlsUpgradeAvailable: true)
            .ServeAsync(connection, Context(TestContext.CancellationToken, time, ShortHeadTimeoutLimits, log, firstHeadClockStartTimestamp: start));
        var upgradeCalled = connection.UpgradeCalled;
        time.Advance(ShortHeadTimeout - OneTick);
        var timersOneTickEarly = time.PendingTimerCount;
        var openBeforeTheDeadline = !serving.IsCompleted;
        time.Advance(OneTick);
        Assert.AreEqual(0, time.PendingTimerCount);
        await serving;

        Assert.IsTrue(upgradeCalled);
        Assert.AreEqual(1, timersOneTickEarly);
        Assert.IsTrue(openBeforeTheDeadline);
        Assert.AreEqual(StartTlsAccepted, LdapResponseTranscript.Of(inner.WrittenBytes).Single());
        Assert.IsFalse(inner.WritesCompleted);
        Assert.IsFalse(inner.Aborted);
        CollectionAssert.AreEqual(
            new[] { "LDAP StartTLS accepted", "The TLS handshake after StartTLS was not complete within the head timeout; closed with nothing more written." },
            log.Notes.ToArray());
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownDuringAStartTlsHandshake_EndsWithTheCancellation()
    {
        using var shutdown = new CancellationTokenSource();
        var log = new RecordingExchangeLog();
        var inner = new InMemoryConnection([StartTls(1)]);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted), isTlsUpgradeAvailable: true)
            .ServeAsync(new StalledUpgradeConnection(inner), Context(shutdown.Token, new ManualTimeProvider(), log: log, shutdownToken: shutdown.Token));
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual(StartTlsAccepted, LdapResponseTranscript.Of(inner.WrittenBytes).Single());
        Assert.AreEqual("LDAP StartTLS accepted", log.Notes.Single());
    }

    [TestMethod]
    public async Task ServeAsync_LimitDuringAStartTlsHandshake_EndsWithNothingMoreWrittenAndNoException()
    {
        using var exchange = new CancellationTokenSource();
        var log = new RecordingExchangeLog();
        var inner = new InMemoryConnection([StartTls(1)]);
        var connection = new StalledUpgradeConnection(inner) { RefusesWritesAfterACancelledUpgrade = true };

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted), isTlsUpgradeAvailable: true)
            .ServeAsync(connection, Context(exchange.Token, new ManualTimeProvider(), log: log));
        await exchange.CancelAsync();
        await serving;

        Assert.AreEqual(StartTlsAccepted, LdapResponseTranscript.Of(inner.WrittenBytes).Single());
        Assert.IsFalse(inner.WritesCompleted);
        Assert.IsFalse(inner.Aborted);
        CollectionAssert.AreEqual(
            new[] { "LDAP StartTLS accepted", "The idle timeout or maximum duration ended the exchange during the StartTLS handshake; closed with nothing more written." },
            log.Notes.ToArray());
    }

    [TestMethod]
    [DataRow("", DisplayName = "No message")]
    [DataRow("3005", DisplayName = "Part of a message")]
    public async Task ServeAsync_AfterASuccessfulStartTls_TheNextMessageHasNoHeadTimeout(string sentAfterTheUpgrade)
    {
        using var exchange = new CancellationTokenSource();
        var time = new ManualTimeProvider();
        var connection = new InMemoryConnection([StartTls(1), Hex(sentAfterTheUpgrade)], peerHalfClosesWhenExhausted: false);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted), isTlsUpgradeAvailable: true)
            .ServeAsync(connection, Context(exchange.Token, time, ShortHeadTimeoutLimits));
        var timersWaiting = time.PendingTimerCount;
        time.Advance(ShortHeadTimeout * 10);
        var openLongAfterTheHeadTimeout = !serving.IsCompleted;
        var writtenWhileOpen = LdapResponseTranscript.Of(connection.WrittenBytes).ToArray();
        await exchange.CancelAsync();
        await serving;

        Assert.IsNotNull(connection.TlsSession);
        Assert.IsTrue(openLongAfterTheHeadTimeout);
        Assert.AreEqual(0, timersWaiting);
        CollectionAssert.AreEqual(new[] { StartTlsAccepted }, writtenWhileOpen);
    }

    [TestMethod]
    public async Task ServeAsync_IdleTimeoutAfterTheRecordedBind_IsTheNoticeOfDisconnectionUnavailable()
    {
        using var exchange = new CancellationTokenSource();
        var log = new RecordingExchangeLog();
        var bind = RecordedFixture.ReadRequestMessages("simple-bind-base-search")[0];
        var connection = new InMemoryConnection([bind], peerHalfClosesWhenExhausted: false);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(exchange.Token, log: log));
        await exchange.CancelAsync();
        await serving;

        CollectionAssert.AreEqual(
            new[]
            {
                "#1 bindResponse success",
                "#0 extendedResponse unavailable \"idle timeout or maximum duration\" [10] 1.3.6.1.4.1.1466.20036",
            },
            LdapResponseTranscript.Of(connection.WrittenBytes).ToArray());
        Assert.IsTrue(connection.WritesCompleted);
        Assert.AreEqual("LDAP Notice of Disconnection: unavailable: idle timeout or maximum duration", log.Notes[^1]);
    }

    [TestMethod]
    public async Task ServeAsync_MaximumDurationBeforeTheFirstMessageIsWhole_IsTheNoticeOfDisconnectionUnavailable()
    {
        using var exchange = new CancellationTokenSource();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var limits = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(exchange.Token, limits: limits));
        await exchange.CancelAsync();
        await serving;

        Assert.AreEqual(
            "#0 extendedResponse unavailable \"idle timeout or maximum duration\" [10] 1.3.6.1.4.1.1466.20036",
            LdapResponseTranscript.Of(connection.WrittenBytes).Single());
    }

    [TestMethod]
    public async Task ServeAsync_MaximumDurationWhileTheHeadTimeoutRuns_IsTheNoticeNotAHeadTimeout()
    {
        using var exchange = new CancellationTokenSource();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(exchange.Token, new ManualTimeProvider()));
        await exchange.CancelAsync();
        await serving;

        Assert.AreEqual(
            "#0 extendedResponse unavailable \"idle timeout or maximum duration\" [10] 1.3.6.1.4.1.1466.20036",
            LdapResponseTranscript.Of(connection.WrittenBytes).Single());
    }

    [TestMethod]
    public async Task ServeAsync_Shutdown_EndsWithNoFarewell()
    {
        using var shutdown = new CancellationTokenSource();
        var bind = RecordedFixture.ReadRequestMessages("simple-bind-base-search")[0];
        var connection = new InMemoryConnection([bind], peerHalfClosesWhenExhausted: false);

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(shutdown.Token, shutdownToken: shutdown.Token));
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual("#1 bindResponse success", LdapResponseTranscript.Of(connection.WrittenBytes).Single());
        Assert.IsFalse(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_NoticeNotWrittenWithinTheDeadline_IsNotedAndTheExchangeEnds()
    {
        var time = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new StalledWriteConnection(new InMemoryConnection([Hex("30050201027E00")]));

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted)).ServeAsync(connection, Context(TestContext.CancellationToken, time, log: log));
        time.Advance(LdapProtocolServer.LimitReplyWriteDeadline);
        await serving;

        Assert.AreEqual(
            "The Notice of Disconnection was not written within the one-second write deadline; the connection was closed.",
            log.Notes[^1]);
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownWhileTheNoticeIsWritten_EndsWithTheCancellation()
    {
        using var shutdown = new CancellationTokenSource();
        var connection = new StalledWriteConnection(new InMemoryConnection([Hex("30050201027E00")]));

        var serving = Server(new UnitTestAuthenticationPolicy(PasswordLoginVerdict.Accepted))
            .ServeAsync(connection, Context(TestContext.CancellationToken, shutdownToken: shutdown.Token));
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    private static byte[] StartTls(int messageId) => Message(messageId, writer =>
    {
        using var extended = writer.PushSequence(LdapTags.ExtendedRequest);
        Text(writer, LdapSession.StartTlsName, LdapTags.Context(0));
    });

    // A connection whose TLS upgrade ends only when cancelled, as a peer that never finishes the handshake.
    private sealed class StalledUpgradeConnection(InMemoryConnection inner) : IConnection
    {
        private bool isUpgradeCancelled;

        public bool UpgradeCalled { get; private set; }

        // As StreamConnection after a cancelled upgrade: every later write throws IOException.
        public bool RefusesWritesAfterACancelledUpgrade { get; init; }

        public EndPoint LocalEndPoint => inner.LocalEndPoint;

        public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

        public TlsSession? TlsSession => inner.TlsSession;

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            RefusesWritesAfterACancelledUpgrade && isUpgradeCancelled
                ? throw new IOException("The connection is unusable after a cancelled TLS upgrade.")
                : inner.WriteAsync(bytes, cancellationToken);

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

        public void Abort() => inner.Abort();

        public async ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken)
        {
            UpgradeCalled = true;
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                isUpgradeCancelled = true;
                throw;
            }

            throw new InvalidOperationException("A stalled handshake ends only by cancellation.");
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    // A connection whose every write waits until it is cancelled, as a peer that reads nothing.
    private sealed class StalledWriteConnection(InMemoryConnection inner) : IConnection
    {
        public EndPoint LocalEndPoint => inner.LocalEndPoint;

        public EndPoint RemoteEndPoint => inner.RemoteEndPoint;

        public TlsSession? TlsSession => inner.TlsSession;

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => inner.ReadAsync(buffer, cancellationToken);

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

        public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => inner.CompleteWritesAsync(cancellationToken);

        public void Abort() => inner.Abort();

        public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => inner.UpgradeToTlsAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
