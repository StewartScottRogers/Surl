using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// The first head clock's deadline over the login check, enhanced authentication's steps and the
/// writes up to <c>CONNACK</c> (BL-2273; ADR-0093 decision 8 and its 2026-11-29 amendment).
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    private const string NoConnackWithinHeadTimeoutNote = "No CONNACK was written within the head timeout; closed with no CONNACK.";

    [TestMethod]
    public async Task ServeAsync_PasswordLoginCheckStillWaitingAtTheHeadDeadline_ClosesWithNoBytes()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var state = NewState(clock);
        var connection = ConnectionSending(staysOpen: true, Connect("c", userName: "u", password: "p"u8.ToArray()));
        var serving = Broker(state, new UnitTestHeldAuthenticationPolicy()).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));

        await AssertEndsAtAsync(serving, clock, ExchangeLimits.Default.HeadTimeout);

        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        Assert.AreEqual(NoConnackWithinHeadTimeoutNote, log.Notes.Single());
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    [DataRow(0, 0, DisplayName = "The first step, on the CONNECT")]
    [DataRow(1, 1, DisplayName = "The step on the client's AUTH")]
    [DataRow(2, 1, DisplayName = "The step that ends the exchange after the server-final")]
    public async Task ServeAsync_AuthenticationStepStillWaitingAtTheHeadDeadline_ClosesWithNoConnack(int stalledStep, int challengesSent)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var policy = new UnitTestSaslAuthenticationPolicy(ScramSha256)
        {
            ScriptedSteps = [UnitTestSaslAuthenticationPolicy.Challenge(ServerFirst), UnitTestSaslAuthenticationPolicy.Challenge(ServerFinal), UnitTestSaslAuthenticationPolicy.Accepted("user")],
            StallsAtStep = stalledStep,
        };
        var connection = ConnectionSending(staysOpen: true, ConnectWithMethod(ScramSha256, ClientFirst), Encode(new Mqtt5ReasonCodeAndPropertiesPacket(
            Mqtt5PacketType.Authentication, Mqtt5ReasonCode.ContinueAuthentication,
            [Mqtt5Property.FromText(Mqtt5PropertyIdentifier.AuthenticationMethod, ScramSha256)])));
        var serving = Broker(NewState(clock), saslPolicy: policy).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));

        await AssertEndsAtAsync(serving, clock, ExchangeLimits.Default.HeadTimeout);

        CollectionAssert.AreEqual(challengesSent == 0 ? [] : Auth(0x18, ScramSha256, ServerFirst), connection.WrittenBytes);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains(NoConnackWithinHeadTimeoutNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_AuthChallengeWriteStillBlockedAtTheHeadDeadline_ClosesWithTheClientNotConnected()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var state = NewState(clock);
        var connection = new Mqtt5StalledWriteConnection(ConnectWithMethod(ScramSha256, ClientFirst));
        var serving = Broker(state, saslPolicy: ScramPolicy()).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));

        await AssertEndsAtAsync(serving, clock, ExchangeLimits.Default.HeadTimeout);

        Assert.Contains(NoConnackWithinHeadTimeoutNote, log.Notes);
        Assert.IsFalse(state.IsConnected("c1"));
        Assert.IsFalse(state.HasSession("c1"));
    }

    [TestMethod]
    public async Task ServeAsync_AcceptingConnackWriteStillBlockedAtTheHeadDeadline_ClosesTheSessionAndUnregistersTheClient()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state, clock);
        var connection = new Mqtt5StalledWriteConnection(Connect("c", will: Will()));
        var serving = Broker(state).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));
        Assert.IsTrue(state.IsConnected("c"));
        Assert.IsTrue(state.HasSession("c"));

        await AssertEndsAtAsync(serving, clock, ExchangeLimits.Default.HeadTimeout);

        Assert.AreEqual(NoConnackWithinHeadTimeoutNote, log.Notes.Single());
        Assert.IsFalse(state.IsConnected("c"));
        Assert.IsFalse(state.HasSession("c"));
        Assert.IsEmpty(published);
    }

    [TestMethod]
    public async Task ServeAsync_RefusingConnackWriteBlockedWhenLessThanItsSecondIsLeft_ClosesAtTheHeadDeadline()
    {
        var clock = new ManualTimeProvider();
        var start = clock.GetTimestamp();
        var left = TimeSpan.FromMilliseconds(500);
        clock.Advance(ExchangeLimits.Default.HeadTimeout - left);
        var log = new RecordingExchangeLog();
        var policy = new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.RefusedCredentials);
        var connection = new Mqtt5StalledWriteConnection(Connect("c", userName: "u", password: "p"u8.ToArray()));
        var context = Context(clock, TestContext.CancellationToken, log: log) with { FirstHeadClockStartTimestamp = start };
        var serving = Broker(policy: policy).ServeAsync(connection, context);

        await AssertEndsAtAsync(serving, clock, left);

        Assert.AreEqual(NoConnackWithinHeadTimeoutNote, log.Notes[^1]);
        Assert.DoesNotContain("The CONNACK 0x86 was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_LoginAnsweredAfterTheHeadDeadline_TakesNoSessionOver()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var state = NewState(clock);
        using var olderCancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var older = new Mqtt5TestPipeConnection();
        var olderServing = Broker(state).ServeAsync(older, Context(clock, olderCancellation.Token));
        older.Send(Connect("s"));
        CollectionAssert.AreEqual(ConnackSuccess, await older.ReadPacketAsync(TestContext.CancellationToken));
        var policy = new UnitTestHeldAuthenticationPolicy(honoursCancellation: false);
        var newer = ConnectionSending(staysOpen: true, Connect("s"));
        var newerServing = Broker(state, policy).ServeAsync(newer, Context(clock, TestContext.CancellationToken, log: log));

        clock.Advance(ExchangeLimits.Default.HeadTimeout);
        policy.Answer(PasswordLoginVerdict.AcceptedUnchecked);
        await newerServing.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsEmpty(newer.WrittenBytes);
        Assert.AreEqual(NoConnackWithinHeadTimeoutNote, log.Notes.Single());
        Assert.IsTrue(state.IsConnected("s"));
        Assert.IsEmpty(older.UnreadServerBytes());
        await olderCancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => olderServing);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledDuringTheLoginCheck_IsNotNotedAsAHeadTimeout()
    {
        var log = new RecordingExchangeLog();
        using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = ConnectionSending(staysOpen: true, Connect("c"));
        var serving = Broker(policy: new UnitTestHeldAuthenticationPolicy()).ServeAsync(connection, Context(new ManualTimeProvider(), idleTimeout.Token, log: log));

        await idleTimeout.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        Assert.IsEmpty(connection.WrittenBytes);
        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_LoginCheckCancellingItselfBeforeTheHeadDeadline_ThrowsAndIsNotNotedAsAHeadTimeout()
    {
        var log = new RecordingExchangeLog();
        var policy = new UnitTestHeldAuthenticationPolicy();
        var connection = ConnectionSending(staysOpen: true, Connect("c"));
        var serving = Broker(policy: policy).ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken, log: log));

        policy.GiveUp();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        Assert.IsEmpty(log.Notes);
    }

    // The exchange has not ended one tick short of timeLeft, and has at it.
    private async Task AssertEndsAtAsync(Task serving, ManualTimeProvider clock, TimeSpan timeLeft)
    {
        clock.Advance(timeLeft - TimeSpan.FromTicks(1));
        Assert.IsTrue(clock.HasTimerDueIn(TimeSpan.FromTicks(1)));
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(TimeSpan.FromTicks(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }
}
