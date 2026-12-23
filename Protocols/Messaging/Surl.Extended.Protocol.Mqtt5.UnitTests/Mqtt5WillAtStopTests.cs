using System.Text;
using Surl.Content;
using Surl.MessageBus;
using static Surl.Extended.Protocol.Mqtt5.UnitTests.Mqtt5BrokerExchange;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A broker that stops publishes every Will still waiting out its delay, and waits for the write of
/// one whose delay has just run out, so a restart holds a retained one (BL-2957, ADR-0093).
/// </summary>
[TestClass]
public sealed class Mqtt5WillAtStopTests
{
    private static readonly string SurlFolderPath = Path.Join(InMemoryContentFileSystem.RootPath, ".surl");

    private readonly ManualTimeProvider clock = new();
    private readonly UnitTestHeldWriteContentFileSystem fileSystem;
    private readonly Surl.MessageBus.MessageBus bus;
    private readonly Mqtt5Broker broker;

    public Mqtt5WillAtStopTests()
    {
        fileSystem = new UnitTestHeldWriteContentFileSystem(new InMemoryContentFileSystem(clock));
        bus = new Surl.MessageBus.MessageBus(clock);
        broker = Broker(new Mqtt5BrokerState(bus));
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PublishPendingWillsAtStopAsync_BeforeTheDelayRunsOut_ARestartHoldsTheRetainedWill()
    {
        await LoseAConnectionWithADelayedRetainedWillAsync();

        await broker.PublishPendingWillsAtStopAsync();

        await AssertARestartHoldsTheWillAsync();
        Assert.IsFalse(clock.HasTimerDueIn(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public async Task PublishPendingWillsAtStopAsync_WhileADueWillIsBeingSaved_WaitsForTheSave()
    {
        await LoseAConnectionWithADelayedRetainedWillAsync();
        fileSystem.HoldWrites();
        clock.Advance(TimeSpan.FromSeconds(5));

        var stopping = broker.PublishPendingWillsAtStopAsync();

        Assert.IsFalse(stopping.IsCompleted);
        fileSystem.ReleaseWrites();
        await stopping.WaitAsync(TestContext.CancellationToken);
        await AssertARestartHoldsTheWillAsync();
    }

    [TestMethod]
    public async Task PublishPendingWillsAtStopAsync_AfterADueWillIsSaved_HasNothingToWaitFor()
    {
        await LoseAConnectionWithADelayedRetainedWillAsync();
        clock.Advance(TimeSpan.FromSeconds(5));

        var stopping = broker.PublishPendingWillsAtStopAsync();

        Assert.IsTrue(stopping.IsCompletedSuccessfully);
        await AssertARestartHoldsTheWillAsync();
    }

    private async Task LoseAConnectionWithADelayedRetainedWillAsync()
    {
        await bus.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        await ServeAsync(
            broker,
            Context(clock, TestContext.CancellationToken),
            Connect(properties: [SessionExpiry(60)], will: Will(WillDelay(5))));
        Assert.IsNull(bus.GetRetainedMessage("w"));
    }

    private async Task AssertARestartHoldsTheWillAsync()
    {
        var restarted = new Surl.MessageBus.MessageBus(clock);
        await restarted.LoadAsync(new MessageBusFiles(fileSystem, SurlFolderPath), TestContext.CancellationToken);
        Assert.AreEqual("gone", Encoding.ASCII.GetString(restarted.GetRetainedMessage("w")!.Payload.Span));
    }
}
