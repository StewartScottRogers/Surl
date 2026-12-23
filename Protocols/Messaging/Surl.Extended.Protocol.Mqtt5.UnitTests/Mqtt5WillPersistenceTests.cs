using System.Text;
using Surl.Content;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A retained Will the broker publishes - at once, or once its Will Delay Interval is settled - is
/// written to the bus's files, so a restart holds it (BL-2954).
/// </summary>
[TestClass]
public sealed class Mqtt5WillPersistenceTests
{
    private static readonly string SurlFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    private readonly ManualTimeProvider clock = new();
    private readonly InMemoryContentFileSystem fileSystem;
    private readonly Surl.MessageBus.MessageBus bus;
    private readonly Mqtt5BrokerState state;

    public Mqtt5WillPersistenceTests()
    {
        fileSystem = new InMemoryContentFileSystem(clock);
        bus = new Surl.MessageBus.MessageBus(clock);
        state = new Mqtt5BrokerState(bus);
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_TheConnectionIsLostWithARetainedWill_ARestartHoldsIt()
    {
        await LoadAsync(bus);

        await ServeAsync(Broker(state), Context(clock, TestContext.CancellationToken), Connect(will: Will()));

        await AssertARestartHoldsTheWillAsync();
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownCancelsTheExchangeOfAClientWithARetainedWill_ARestartHoldsIt()
    {
        await LoadAsync(bus);
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var connection = new ShutdownAfterLastByteConnection([Connect(will: Will()), PingRequest], shutdown);

        try
        {
            await Broker(state).ServeAsync(connection, ServerStoppingContext(clock, shutdown.Token));
        }
        catch (OperationCanceledException)
        {
            // Allowed: the exchange was cancelled.
        }

        await AssertARestartHoldsTheWillAsync();
    }

    [TestMethod]
    public async Task ServeAsync_ARetainedWillsDelayPasses_ARestartHoldsIt()
    {
        await LoadAsync(bus);
        await ServeAsync(Broker(state), Context(clock, TestContext.CancellationToken), DelayedWillConnect());
        Assert.IsNull(bus.GetRetainedMessage("w"));

        clock.Advance(TimeSpan.FromSeconds(5));

        await AssertARestartHoldsTheWillAsync();
    }

    [TestMethod]
    public async Task ServeAsync_ACleanStartSettlesADelayedRetainedWill_ARestartHoldsIt()
    {
        await LoadAsync(bus);
        var broker = Broker(state);
        await ServeAsync(broker, Context(clock, TestContext.CancellationToken), DelayedWillConnect());

        await ServeAsync(broker, Context(clock, TestContext.CancellationToken), Connect(), DisconnectNormally);

        await AssertARestartHoldsTheWillAsync();
    }

    [TestMethod]
    public async Task ScheduleWill_ReplacingAPendingRetainedWill_ARestartHoldsTheReplacedOne()
    {
        await LoadAsync(bus);
        var will = Mqtt5ApplicationMessage.FromWill(Will());
        await state.ScheduleWill("c", will, null, TimeSpan.FromSeconds(5), clock, new RecordingExchangeLog());

        await state.ScheduleWill("c", will with { Topic = "other" }, null, TimeSpan.FromSeconds(5), clock, new RecordingExchangeLog());

        await AssertARestartHoldsTheWillAsync();
    }


    private static byte[] DelayedWillConnect() =>
        Connect(properties: [SessionExpiry(60)], will: Will(WillDelay(5)));

    private Task<BusSaveResult> LoadAsync(Surl.MessageBus.MessageBus loaded) =>
        loaded.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);

    private async Task AssertARestartHoldsTheWillAsync()
    {
        var restarted = new Surl.MessageBus.MessageBus(clock);
        await LoadAsync(restarted);
        Assert.AreEqual("gone", Encoding.ASCII.GetString(restarted.GetRetainedMessage("w")!.Payload.Span));
    }
}
