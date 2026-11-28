using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// The one-second write deadline of a refusing <c>CONNACK</c> and of the broker's
/// <c>DISCONNECT</c> (BL-2142; ADR-0006 section 5, ADR-0093 decision 6), to a client that reads
/// nothing.
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    private static readonly TimeSpan OneMillisecond = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan JustUnderOneSecond = TimeSpan.FromSeconds(1) - OneMillisecond;

    [TestMethod]
    public async Task ServeAsync_DisconnectPacketTooLargeToAClientThatReadsNothing_GivesUpAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state, clock);
        var connection = new Mqtt5StalledAfterConnackConnection([.. Connect("c", will: Will()), .. Publish("t", new string('a', 100), 0, 0)]);
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 100 };
        var serving = Broker(state).ServeAsync(connection, Context(clock, TestContext.CancellationToken, limits, log));
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.Contains("The DISCONNECT 0x95 was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
        Assert.AreEqual("w", published.Single().Topic);
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    public async Task ServeAsync_RefusingConnackToAClientThatReadsNothing_GivesUpAfterOneSecondWithoutAborting()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var connection = new Mqtt5StalledAfterConnackConnection(Connect("c"), completingWrites: 0);
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 10 };
        var serving = Broker().ServeAsync(connection, Context(clock, TestContext.CancellationToken, limits, log));
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        Assert.IsFalse(connection.Aborted);
        Assert.Contains("The CONNACK 0x95 was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ServerStoppingWithAClientThatReadsNothing_GivesUpOnTheNoticeAfterOneSecond_MQTT5_3_14_2_1_2()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5StalledAfterConnackConnection(Connect("c"));
        var serving = Broker().ServeAsync(connection, ServerStoppingContext(clock, stopping.Token, log));
        await connection.ConnectAcknowledged.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        await stopping.CancelAsync();
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);

        await Assert.ThrowsAsync<OperationCanceledException>(() => AssertEndsAfterOneSecondAsync(serving, clock));

        Assert.IsFalse(connection.Aborted);
        Assert.Contains("The DISCONNECT 0x8B was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ServerStoppingWhileADisconnectIsStillBeingWritten_SaysSoWithinOneSecondAndThrows()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5StalledAfterConnackConnection([.. Connect("c"), .. Connect("c")]);
        var serving = Broker().ServeAsync(connection, ServerStoppingContext(clock, stopping.Token, log));
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);
        await stopping.CancelAsync();
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);

        await Assert.ThrowsAsync<OperationCanceledException>(() => AssertEndsAfterOneSecondAsync(serving, clock));

        Assert.Contains("The DISCONNECT 0x8B was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
        Assert.DoesNotContain("The DISCONNECT 0x82 was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
    }

    [TestMethod]
    [DataRow(false, "82", DisplayName = "A second CONNECT: DISCONNECT 0x82")]
    [DataRow(true, "8B", DisplayName = "The server stopping: DISCONNECT 0x8B")]
    public async Task ServeAsync_DeliveryInProgressThatNeverCompletes_GivesUpOnTheDisconnectAfterOneSecond(bool serverStops, string reasonCode)
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state, clock);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5StuckDeliveryConnection();
        var serving = Broker(state).ServeAsync(connection, ServerStoppingContext(clock, stopping.Token, log));
        connection.Client.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.Client.ReadPacketAsync(TestContext.CancellationToken));
        connection.Client.Send(Subscribe(1, ("t", 0)));
        _ = await connection.Client.ReadPacketAsync(TestContext.CancellationToken);
        state.Bus.Publish(new BusMessage("t", "hi"u8.ToArray()));
        await connection.DeliveryStarted.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        if (serverStops)
        {
            await stopping.CancelAsync();
        }
        else
        {
            connection.Client.Send(Connect("c"));
        }

        await connection.StopRequested.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        await WaitForFarewellDeadlineTimerAsync(clock);

        var failure = await CaptureAsync(AssertEndsAfterOneSecondAsync(serving, clock));

        Assert.AreEqual(serverStops, failure is OperationCanceledException);
        Assert.IsFalse(connection.Aborted);
        Assert.IsEmpty(connection.Client.UnreadServerBytes());
        Assert.Contains($"The DISCONNECT 0x{reasonCode} was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    public async Task ServeAsync_DisconnectAfterRetainedToAClientThatReadsNothing_GivesUpAfterOneSecondAndDiscardsTheWill()
    {
        var clock = new ManualTimeProvider();
        var log = new RecordingExchangeLog();
        var published = PublishedBy(out var state, clock);
        var connection = new Mqtt5StalledAfterConnackConnection([.. Connect("c", will: Will()), .. Subscribe(1, ("t", 0))], completingWrites: 2);
        var serving = Broker(state, disconnectsAfterRetained: true).ServeAsync(connection, Context(clock, TestContext.CancellationToken, log: log));
        await connection.NextStalledWriteAsync(TestContext.CancellationToken);

        await AssertEndsAfterOneSecondAsync(serving, clock);

        Assert.Contains("The DISCONNECT 0x00 was not written within its 1-second write deadline; the connection is closed without it.", log.Notes);
        Assert.IsEmpty(published);
    }

    // Waits for the broker to have started the one-second deadline, so advancing the clock fires it.
    private async Task WaitForFarewellDeadlineTimerAsync(ManualTimeProvider clock)
    {
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        giveUp.CancelAfter(TimeSpan.FromSeconds(30));
        while (!clock.HasTimerDueIn(Mqtt5BrokerConnection.FarewellWriteDeadline))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), giveUp.Token);
        }
    }

    // The exchange has not ended a millisecond short of one second, and has at one second.
    private async Task AssertEndsAfterOneSecondAsync(Task serving, ManualTimeProvider clock)
    {
        clock.Advance(JustUnderOneSecond);
        Assert.IsFalse(serving.IsCompleted);
        clock.Advance(OneMillisecond);
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }

    private static async Task<Exception?> CaptureAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
