using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// The one-shot read and the deliveries it stops (BL-2175; ADR-0093 decision 9): a <c>PUBLISH</c>
/// the sending loop has put in flight, or a resumed session has still to resend, is written before
/// the retained messages, so the client can acknowledge it.
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    // PUBLISH QoS 1, topic "t", Packet Identifier 1, no properties, payload "go".
    private static readonly byte[] LiveQos1OnT = [0x32, 0x08, 0x00, 0x01, 0x74, 0x00, 0x01, 0x00, 0x67, 0x6F];

    // PUBLISH DUP, QoS 1, topic "r", Packet Identifiers 1 and 2, no properties, payload "go".
    private static readonly byte[] ResentFirst = [0x3A, 0x08, 0x00, 0x01, 0x72, 0x00, 0x01, 0x00, 0x67, 0x6F];
    private static readonly byte[] ResentSecond = [0x3A, 0x08, 0x00, 0x01, 0x72, 0x00, 0x02, 0x00, 0x67, 0x6F];

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWhileALiveDeliveryIsBeingWritten_SendsItWholeThenTheRetainedMessagesAndDisconnect0x00()
    {
        var clock = new ManualTimeProvider();
        var (state, session, published) = OneShotStateWithAKeptSession(clock);
        var connection = new Mqtt5HeldPublishConnection(holdsSuback: true);
        var serving = ServeOneShotResumption(state, connection, Context(clock, TestContext.CancellationToken));
        await AssertNextPacketAsync(connection, ConnackSessionPresent);
        connection.Client.Send(Subscribe(1, ("t", 1), ("u", 1)));
        // Published while the SUBACK is being written, so the sending loop puts it in flight and
        // waits to write it before the one-shot read stops the loop.
        await connection.SubackStarted.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        state.Bus.Publish(new BusMessage("t", "go"u8.ToArray()) { QualityOfService = BusQualityOfService.AtLeastOnce });
        await WaitUntilAsync(() => InFlightCount(session) == 1);

        connection.ReleaseSuback();
        await AssertNextPacketAsync(connection, SubackBothQos1);
        await WaitUntilAsync(() => clock.HasTimerDueIn(OneAndAHalfKeepAlives));
        connection.ReleasePublishes(3);

        await AssertNextPacketAsync(connection, LiveQos1OnT);
        connection.Client.Send(Puback1);
        await AssertNextPacketAsync(connection, [0x33, 0x08, 0x00, 0x01, 0x74, 0x00, 0x02, 0x00, 0x68, 0x69]);
        connection.Client.Send(Puback2);
        await AssertNextPacketAsync(connection, [0x33, 0x08, 0x00, 0x01, 0x75, 0x00, 0x03, 0x00, 0x68, 0x69]);
        await AssertNextPacketAsync(connection, DisconnectNormally);
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        Assert.IsEmpty(published.Where(message => message.Topic == "w"));
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWhileAResumedSessionIsStillResending_ResendsAllThenTheRetainedMessagesAndDisconnect0x00()
    {
        var clock = new ManualTimeProvider();
        var (state, serving, connection) = await StopTheLoopDuringAResendAsync(clock, Context(clock, TestContext.CancellationToken));

        connection.ReleasePublishes(3);

        await AssertNextPacketAsync(connection, ResentSecond);
        connection.Client.Send(Puback1);
        connection.Client.Send(Puback2);
        await AssertNextPacketAsync(connection, [0x33, 0x08, 0x00, 0x01, 0x74, 0x00, 0x03, 0x00, 0x68, 0x69]);
        connection.Client.Send([0x40, 0x02, 0x00, 0x03]);
        await AssertNextPacketAsync(connection, [0x33, 0x08, 0x00, 0x01, 0x75, 0x00, 0x04, 0x00, 0x68, 0x69]);
        await AssertNextPacketAsync(connection, DisconnectNormally);
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        Assert.IsFalse(state.IsConnected("s"));
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithAResendNotWrittenWithinTheKeepAlive_SendsDisconnect0x8D()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var (_, serving, connection) = await StopTheLoopDuringAResendAsync(clock, Context(clock, TestContext.CancellationToken, log: log));

        await AdvanceEachKeepAliveStretchUntilAsync(clock, connection, Disconnect(0x8D));

        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        Assert.IsEmpty(connection.Client.UnreadServerBytes());
        Assert.Contains(
            "The deliveries in progress were not written within one and a half times the Keep Alive; sent DISCONNECT 0x8D and closed.",
            log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedWithResendsStillBeingWrittenPastTheKeepAlive_KeepsWaiting()
    {
        var clock = new ManualTimeProvider();
        var (_, serving, connection) = await StopTheLoopDuringAResendAsync(clock, Context(clock, TestContext.CancellationToken), inFlight: 3);

        // The second resend is written within the first stretch of the wait; the third is not.
        clock.Advance(TimeSpan.FromSeconds(30));
        connection.ReleasePublishes();
        await AssertNextPacketAsync(connection, ResentSecond);
        await connection.NextPublishWriteAsync(TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(15));
        await WaitUntilAsync(() => clock.HasTimerDueIn(OneAndAHalfKeepAlives));
        Assert.IsEmpty(connection.Client.UnreadServerBytes());
        clock.Advance(OneAndAHalfKeepAlives);

        await AssertNextPacketAsync(connection, Disconnect(0x8D));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task ServeAsync_SessionTakenOverWhileTheOneShotReadWaitsForAResend_SendsDisconnect0x8E_MQTT5_3_1_4_3()
    {
        var clock = new ManualTimeProvider();
        var (state, serving, connection) = await StopTheLoopDuringAResendAsync(clock, Context(clock, TestContext.CancellationToken));

        var connecting = Mqtt5TestClient.ConnectAsync(Broker(state), Context(clock, TestContext.CancellationToken), Connect("s"));

        await AssertNextPacketAsync(connection, Disconnect(0x8E));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var newer = await connecting;
        Assert.IsEmpty(await newer.DisconnectAsync());
    }

    [TestMethod]
    public async Task ServeAsync_ServerStoppingWhileTheOneShotReadWaitsForAResendThatNeverCompletes_EndsWithinTheWriteDeadline()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var (_, serving, _) = await StopTheLoopDuringAResendAsync(clock, ServerStoppingContext(clock, stopping.Token, log), publishIgnoresCancellation: true);

        await stopping.CancelAsync();
        await WaitForFarewellDeadlineTimerAsync(clock);

        await Assert.ThrowsAsync<OperationCanceledException>(() => AssertEndsAfterOneSecondAsync(serving, clock));
        Assert.Contains("The DISCONNECT 0x8B was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
    }

    // One and a half times the Keep Alive of 30 seconds.
    private static TimeSpan OneAndAHalfKeepAlives => TimeSpan.FromSeconds(45);

    // A resumed session with PUBLISHes in flight, whose client's SUBSCRIBE is there to be read as
    // the broker starts resending: the SUBACK goes after the first, and the one-shot read stops the
    // sending loop while the second is held, which this returns once it has happened.
    private async Task<(Mqtt5BrokerState State, Task Serving, Mqtt5HeldPublishConnection Connection)> StopTheLoopDuringAResendAsync(
        ManualTimeProvider clock,
        ExchangeContext context,
        bool publishIgnoresCancellation = false,
        int inFlight = 2)
    {
        var (state, session, _) = OneShotStateWithAKeptSession(clock);
        var delivery = new Mqtt5Delivery(new BusMessage("r", "go"u8.ToArray()) { QualityOfService = BusQualityOfService.AtLeastOnce }, 1, false, []);
        for (var index = 0; index < inFlight; index++)
        {
            session.PutInFlight(delivery);
        }

        var connection = new Mqtt5HeldPublishConnection(publishIgnoresCancellation: publishIgnoresCancellation);
        connection.Client.Send(Connect("s", properties: [SessionExpiry(60), ReceiveMaximumProperty(1)], will: Will(), cleanStart: false));
        connection.Client.Send(Subscribe(1, ("t", 1), ("u", 1)));

        var serving = Broker(state, disconnectsAfterRetained: true).ServeAsync(connection, context);
        await AssertNextPacketAsync(connection, ConnackSessionPresent);
        connection.ReleasePublishes();
        await AssertNextPacketAsync(connection, ResentFirst);
        await AssertNextPacketAsync(connection, SubackBothQos1);
        await WaitUntilAsync(() => clock.HasTimerDueIn(OneAndAHalfKeepAlives));
        await connection.NextPublishWriteAsync(TestContext.CancellationToken);
        await connection.NextPublishWriteAsync(TestContext.CancellationToken);
        return (state, serving, connection);
    }

    // A state retaining "hi" on "t" and "u", with a session kept for client "s".
    private static (Mqtt5BrokerState State, Mqtt5Session Session, IEnumerable<BusMessage> Published) OneShotStateWithAKeptSession(ManualTimeProvider clock)
    {
        var state = NewState(clock);
        foreach (var topic in (string[])["t", "u"])
        {
            state.Bus.Publish(new BusMessage(topic, "hi"u8.ToArray()) { Retain = true, QualityOfService = BusQualityOfService.AtLeastOnce });
        }

        var session = state.OpenSession("s", null, cleanStart: true, TimeSpan.FromSeconds(60), "mqtt5", out _)!;
        state.CloseSession(session, clock);
        return (state, session, PublishedOn(state));
    }

    private static Task ServeOneShotResumption(Mqtt5BrokerState state, Mqtt5HeldPublishConnection connection, ExchangeContext context)
    {
        connection.Client.Send(Connect("s", properties: [SessionExpiry(60), ReceiveMaximumProperty(1)], will: Will(), cleanStart: false));
        return Broker(state, disconnectsAfterRetained: true).ServeAsync(connection, context);
    }

    private static int InFlightCount(Mqtt5Session session)
    {
        lock (session.InFlightGate)
        {
            return session.InFlight.Count;
        }
    }

    private async Task AssertNextPacketAsync(Mqtt5HeldPublishConnection connection, byte[] expected)
    {
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        giveUp.CancelAfter(TimeSpan.FromSeconds(30));
        CollectionAssert.AreEqual(expected, await connection.Client.ReadPacketAsync(giveUp.Token));
    }

    // The broker counts a delivery write that completes during a stretch of the wait as progress and
    // starts another stretch. The write of the first resend completes on the broker's thread after
    // the test has read its bytes, so on a loaded machine it can land inside the first stretch, and
    // one advance is not enough. Each stretch's timer is advanced once, as it appears, until the
    // expected packet arrives.
    private async Task AdvanceEachKeepAliveStretchUntilAsync(ManualTimeProvider clock, Mqtt5HeldPublishConnection connection, byte[] expected)
    {
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        giveUp.CancelAfter(TimeSpan.FromSeconds(30));
        var next = connection.Client.ReadPacketAsync(giveUp.Token);
        while (!next.IsCompleted)
        {
            if (clock.HasTimerDueIn(OneAndAHalfKeepAlives))
            {
                clock.Advance(OneAndAHalfKeepAlives);
            }

            await Task.WhenAny(next, Task.Delay(TimeSpan.FromMilliseconds(10), giveUp.Token));
        }

        CollectionAssert.AreEqual(expected, await next);
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        giveUp.CancelAfter(TimeSpan.FromSeconds(30));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), giveUp.Token);
        }
    }
}
