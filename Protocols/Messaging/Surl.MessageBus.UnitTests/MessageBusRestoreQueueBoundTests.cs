using System.Text;

namespace Surl.MessageBus;

/// <summary>
/// A restore does not count the live queues it keeps against the snapshot's, so it may leave the bus
/// holding more than <see cref="MessageBus.MaxQueues"/>; no new queue is declared until the count is
/// below it again (BL-2110; ADR-0146, Amendment 14).
/// </summary>
[TestClass]
public sealed class MessageBusRestoreQueueBoundTests
{
    private readonly SettableTimeProvider clock = new();

    [TestMethod]
    public void Restore_OnAFullBusKeepingLiveQueues_HoldsThemAndEverySnapshotQueuePastMaxQueues()
    {
        var bus = new MessageBus(clock, maxQueues: 2);
        using var connection = bus.Connect();
        var snapshot = SnapshotOfTwoQueues(bus, connection);
        connection.DeclareQueue("exclusive", new BusQueueFlags(Exclusive: true));
        connection.DeclareQueue("consumed");
        using var consumer = connection.Consume("consumed", _ => { }).Consumer!;

        bus.Restore(snapshot);

        CollectionAssert.AreEqual(
            new[] { MessageBusOutcome.Succeeded, MessageBusOutcome.Succeeded, MessageBusOutcome.Succeeded, MessageBusOutcome.Succeeded },
            Outcomes(connection, "snapshot-a", "snapshot-b", "exclusive", "consumed"));
        Assert.AreEqual(1, connection.InspectQueue("snapshot-a").ReadyMessageCount);
    }

    [TestMethod]
    public void Restore_LeavingTheBusPastMaxQueues_DeclaresANewQueueOnlyOnceBelowIt()
    {
        var bus = new MessageBus(clock, maxQueues: 2);
        using var connection = bus.Connect();
        var snapshot = SnapshotOfTwoQueues(bus, connection);
        connection.DeclareQueue("exclusive", new BusQueueFlags(Exclusive: true));
        connection.DeclareQueue("consumed");
        using var consumer = connection.Consume("consumed", _ => { }).Consumer!;
        bus.Restore(snapshot);

        var pastTheBound = connection.DeclareQueue("new").Outcome;
        var redeclared = connection.DeclareQueue("snapshot-a").Outcome;
        connection.DeleteQueue("snapshot-a");
        connection.DeleteQueue("snapshot-b");
        var atTheBound = connection.DeclareQueue("new").Outcome;
        connection.DeleteQueue("exclusive");
        var belowTheBound = connection.DeclareQueue("new").Outcome;

        Assert.AreEqual(MessageBusOutcome.TooManyQueues, pastTheBound);
        Assert.AreEqual(MessageBusOutcome.Succeeded, redeclared);
        Assert.AreEqual(MessageBusOutcome.TooManyQueues, atTheBound);
        Assert.AreEqual(MessageBusOutcome.Succeeded, belowTheBound);
    }

    [TestMethod]
    public void Restore_ASnapshotTakenPastMaxQueues_PutsBackEveryQueueItHolds()
    {
        var bus = new MessageBus(clock, maxQueues: 2);
        using var connection = bus.Connect();
        var snapshot = SnapshotOfTwoQueues(bus, connection);
        connection.DeclareQueue("consumed");
        using var consumer = connection.Consume("consumed", _ => { }).Consumer!;
        bus.Restore(snapshot);
        var pastTheBound = bus.TakeSnapshot();
        foreach (var name in new[] { "snapshot-a", "snapshot-b", "consumed" })
        {
            connection.DeleteQueue(name);
        }

        bus.Restore(pastTheBound);

        CollectionAssert.AreEqual(
            new[] { MessageBusOutcome.Succeeded, MessageBusOutcome.Succeeded, MessageBusOutcome.Succeeded },
            Outcomes(connection, "snapshot-a", "snapshot-b", "consumed"));
    }

    // Takes a snapshot of two queues, the first holding one message, then deletes both.
    private static MessageBusSnapshot SnapshotOfTwoQueues(MessageBus bus, BusConnection connection)
    {
        connection.DeclareQueue("snapshot-a");
        connection.DeclareQueue("snapshot-b");
        bus.PublishToQueue("snapshot-a", new BusMessage("t", Encoding.UTF8.GetBytes("kept")));
        var snapshot = bus.TakeSnapshot();
        connection.DeleteQueue("snapshot-a");
        connection.DeleteQueue("snapshot-b");
        return snapshot;
    }

    private static MessageBusOutcome[] Outcomes(BusConnection connection, params string[] names) =>
        [.. names.Select(name => connection.InspectQueue(name).Outcome)];
}
