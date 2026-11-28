using Surl.MessageBus;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A connection whose delivery of a <c>PUBLISH</c> throws (BL-2166): its session is closed, its
/// Will settled (MQTT 5.0 section 3.1.2.5) and its client registration ended as for any other
/// close, and then the exchange throws the failed write's exception.
/// </summary>
public sealed partial class Mqtt5BrokerTests
{
    [TestMethod]
    public async Task ServeAsync_DeliveryWriteThrows_PublishesTheWillEndsTheRegistrationAndThrows_MQTT5_3_1_2_5()
    {
        var published = PublishedBy(out var state);
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = await ServeUntilADeliveryFailsAsync(state, connection);
        connection.Client.Abort();

        var failure = await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreSame(connection.DeliveryFailure, failure);
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
        Assert.IsFalse(state.HasSession("c"));
    }

    [TestMethod]
    public async Task ServeAsync_ConnectAfterADeliveryWriteThrew_AnswersConnackSuccess()
    {
        var state = NewState();
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = await ServeUntilADeliveryFailsAsync(state, connection);
        connection.Client.Abort();
        await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        var later = await ServeAsync(Broker(state), Context(new ManualTimeProvider(), TestContext.CancellationToken), Connect("c"), DisconnectNormally);

        CollectionAssert.AreEqual(ConnackSuccess, later.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_ProtocolErrorAfterADeliveryWriteThrew_SendsTheDisconnectPublishesTheWillAndThrows()
    {
        var published = PublishedBy(out var state);
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = await ServeUntilADeliveryFailsAsync(state, connection);
        connection.Client.Send(Connect("c"));

        var failure = await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreSame(connection.DeliveryFailure, failure);
        CollectionAssert.AreEqual(Disconnect(0x82), connection.Client.UnreadServerBytes());
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    public async Task ServeAsync_ClientDisconnectsNormallyAfterADeliveryWriteThrew_DiscardsTheWillEndsTheRegistrationAndThrows()
    {
        var published = PublishedBy(out var state);
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = await ServeUntilADeliveryFailsAsync(state, connection);
        connection.Client.Send(DisconnectNormally);

        var failure = await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreSame(connection.DeliveryFailure, failure);
        Assert.IsEmpty(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    public async Task ServeAsync_ServerStoppingOnAConnectionWhoseWritesThrow_PublishesTheWillAndEndsTheRegistration()
    {
        var published = PublishedBy(out var state);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = await ServeUntilADeliveryFailsAsync(state, connection, stopping.Token);
        connection.EveryWriteFails = true;
        await stopping.CancelAsync();

        var failure = await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreSame(connection.DeliveryFailure, failure);
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }

    [TestMethod]
    public async Task ServeAsync_ServerStoppingNoticeThatThrows_PublishesTheWillEndsTheRegistrationAndThrowsIt()
    {
        var published = PublishedBy(out var state);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new Mqtt5FailingDeliveryConnection();
        var serving = Broker(state).ServeAsync(connection, ServerStoppingContext(new ManualTimeProvider(), stopping.Token));
        connection.Client.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.Client.ReadPacketAsync(TestContext.CancellationToken));
        connection.EveryWriteFails = true;
        await stopping.CancelAsync();

        var failure = await CaptureAsync(serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));

        Assert.AreSame(connection.LaterWriteFailure, failure);
        Assert.ContainsSingle(published.Where(message => message.Topic == "w"));
        Assert.IsFalse(state.IsConnected("c"));
    }

    // Client c, with a Will, subscribes to t; a message published on t then fails to be written.
    private async Task<Task> ServeUntilADeliveryFailsAsync(Mqtt5BrokerState state, Mqtt5FailingDeliveryConnection connection, CancellationToken? serverStopping = null)
    {
        var context = serverStopping is { } stopping
            ? ServerStoppingContext(new ManualTimeProvider(), stopping)
            : Context(new ManualTimeProvider(), TestContext.CancellationToken);
        var serving = Broker(state).ServeAsync(connection, context);
        connection.Client.Send(Connect("c", will: Will()));
        CollectionAssert.AreEqual(ConnackSuccess, await connection.Client.ReadPacketAsync(TestContext.CancellationToken));
        connection.Client.Send(Subscribe(1, ("t", 0)));
        _ = await connection.Client.ReadPacketAsync(TestContext.CancellationToken);
        state.Bus.Publish(new BusMessage("t", "hi"u8.ToArray()));
        await connection.DeliveryFailed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        return serving;
    }
}
