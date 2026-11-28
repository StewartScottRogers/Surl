using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// The write deadline of every <c>-ERR</c> the server closes a connection after (BL-2140;
/// ADR-0006 section 5 and amendment 3): one second on the exchange's clock, then a close without
/// an abort, however little the client reads.
/// </summary>
public sealed partial class NatsServerConnectionTests
{
    [TestMethod]
    public void ClosingErrorWriteDeadline_IsOneSecond() =>
        Assert.AreEqual(TimeSpan.FromSeconds(1), NatsServerOptions.ClosingErrorWriteDeadline);

    [TestMethod]
    public async Task ServeAsync_PayloadViolationNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var connection = new UnitTestNatsClientConnection { HoldWritesAfter = 1 };
        var client = Open(NewServer(), string.Empty, connection, clock);
        await WaitUntilAsync(() => connection.Written.Length > 0);
        connection.Send(Connect() + "PUB foo 2000000\r\n");
        await WaitUntilAsync(() => connection.WriteAttempts == 2 && clock.PendingTimerCount == 1);

        await AssertEndsAfterOneSecondAsync(client.Serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(string.Empty, Answers(connection.Written));
        CollectionAssert.Contains(client.Log.Notes.ToList(), MissedDeadlineNote("Maximum Payload Violation"));
    }

    [TestMethod]
    public async Task ServeAsync_ViolationBehindAnUnreadAnswer_EndsAfterOneSecond()
    {
        var clock = new ManualTimeProvider();
        var connection = new UnitTestNatsClientConnection { HoldWritesAfter = 1 };
        var client = Open(NewServer(), string.Empty, connection, clock);
        await WaitUntilAsync(() => connection.Written.Length > 0);
        connection.Send(Connect() + "PING\r\nBOGUS\r\n");
        await WaitUntilAsync(() => connection.WriteAttempts == 2
            && client.Log.Notes.Any(note => note.Contains("Unknown Protocol Operation", StringComparison.Ordinal))
            && clock.PendingTimerCount == 1);

        await AssertEndsAfterOneSecondAsync(client.Serving, clock);

        Assert.AreEqual(string.Empty, Answers(connection.Written));
        CollectionAssert.Contains(client.Log.Notes.ToList(), MissedDeadlineNote("Unknown Protocol Operation"));
    }

    [TestMethod]
    public async Task ServeAsync_StaleConnectionNeverTaken_EndsOneSecondAfterTheError()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestNatsClientConnection { HoldWritesAfter = 1 };
        var serving = NewServer().ServeAsync(connection, Context(clock, log, TestContext.CancellationToken));
        await ConnectAsync(connection, clock, log);
        for (var interval = 0; interval < 2; interval++)
        {
            clock.Advance(TimeSpan.FromSeconds(30));
            await WaitUntilAsync(() => clock.PendingTimerCount == 1);
        }

        clock.Advance(TimeSpan.FromSeconds(30));
        await WaitUntilAsync(() => log.Notes.Any(note => note.Contains("Stale Connection", StringComparison.Ordinal)) && clock.PendingTimerCount == 1);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        Assert.IsFalse(connection.Aborted);
        CollectionAssert.Contains(log.Notes.ToList(), MissedDeadlineNote("Stale Connection"));
    }

    [TestMethod]
    public async Task ServeAsync_AuthorizationTimeoutNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var connection = new UnitTestNatsClientConnection { HoldWritesAfter = 1 };
        var client = Open(NewServer(), "CONNECT {", connection, clock);
        await WaitUntilAsync(() => connection.Written.Length > 0 && clock.PendingTimerCount == 1);
        clock.Advance(TimeSpan.FromSeconds(30));
        await WaitUntilAsync(() => connection.WriteAttempts == 2 && clock.PendingTimerCount == 1);

        await AssertEndsAfterOneSecondAsync(client.Serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(string.Empty, Answers(connection.Written));
        CollectionAssert.Contains(client.Log.Notes.ToList(), MissedDeadlineNote("Authorization Timeout"));
    }

    [TestMethod]
    public async Task ServeAsync_NatssAuthorizationTimeoutNeverTaken_EndsAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestTlsClientConnection(true, [], [], clock, closesWhenExhausted: false) { HoldWritesAfter = 1 };
        var serving = Server(new UnitTestNatsAuthenticationPolicy()).ServeAsync(connection, TlsContext(clock, log));
        await WaitUntilAsync(() => clock.PendingTimerCount == 2);
        clock.Advance(NatsServerOptions.TlsFirstWait);
        await WaitUntilAsync(() => connection.Written.Length > 0 && clock.PendingTimerCount == 2);
        clock.Advance(TimeSpan.FromSeconds(30) - NatsServerOptions.TlsFirstWait);
        await WaitUntilAsync(() => connection.WriteAttempts == 2);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(string.Empty, AfterInfo(connection.Written));
        CollectionAssert.Contains(log.Notes.ToList(), MissedDeadlineNote("Authorization Timeout"));
    }

    [TestMethod]
    public async Task ServeAsync_NatssTlsRequiredNeverTaken_EndsAfterOneSecond()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new UnitTestTlsClientConnection(false, Encoding.UTF8.GetBytes(AliceConnect), [], clock) { HoldWritesAfter = 1 };
        var serving = Server(new UnitTestNatsAuthenticationPolicy()).ServeAsync(connection, TlsContext(clock, log));
        await WaitUntilAsync(() => connection.WriteAttempts == 2);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        CollectionAssert.Contains(log.Notes.ToList(), MissedDeadlineNote("Secure Connection - TLS Required"));
    }

    [TestMethod]
    public async Task ServeAsync_ViolationWhoseWritesNeverComplete_EndsAfterOneSecond()
    {
        var clock = new ManualTimeProvider();
        var connection = new UnitTestNatsClientConnection { NeverCompletesWrites = true };
        var client = Open(NewServer(), Connect() + "BOGUS\r\n", connection, clock);
        await WaitUntilAsync(() => connection.IsCompletingWrites);

        await AssertEndsAfterOneSecondAsync(client.Serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual("-ERR 'Unknown Protocol Operation'\r\n", Answers(connection.Written));
        CollectionAssert.Contains(client.Log.Notes.ToList(), MissedDeadlineNote("Unknown Protocol Operation"));
    }

    [TestMethod]
    public async Task ServeAsync_ViolationTaken_CompletesTheWrites()
    {
        var connection = new InMemoryConnection([Encoding.UTF8.GetBytes(Connect() + "BOGUS\r\n")], new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 4222));

        await NewServer().ServeAsync(connection, Context(new ManualTimeProvider(), cancellation: TestContext.CancellationToken));

        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileAClosingErrorIsUnread_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var connection = new UnitTestNatsClientConnection { HoldWritesAfter = 1 };
        var serving = NewServer().ServeAsync(connection, Context(clock, cancellation: cancellation.Token));
        await WaitUntilAsync(() => connection.Written.Length > 0);
        connection.Send(Connect() + "BOGUS\r\n");
        await WaitUntilAsync(() => connection.WriteAttempts == 2 && clock.PendingTimerCount == 1);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileTheTlsTimeoutErrorIsUnread_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        var clock = new ManualTimeProvider();
        var connection = new UnitTestTlsClientConnection(false, Encoding.UTF8.GetBytes(AliceConnect), [], clock) { HoldWritesAfter = 1 };
        var serving = Server(new UnitTestNatsAuthenticationPolicy()).ServeAsync(connection, TlsContext(clock, cancellation: cancellation.Token));
        await WaitUntilAsync(() => connection.WriteAttempts == 2);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    private static string MissedDeadlineNote(string errorText) =>
        $"-ERR '{errorText}' was not written and the writes completed within the one-second write deadline; closed.";

    // The exchange is still running a millisecond short of one second on the clock, and ends at it.
    private async Task AssertEndsAfterOneSecondAsync(Task serving, ManualTimeProvider clock)
    {
        var pending = clock.PendingTimerCount;
        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.AreEqual(pending, clock.PendingTimerCount);
        Assert.IsFalse(serving.IsCompleted);

        clock.Advance(TimeSpan.FromMilliseconds(1));

        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }
}
