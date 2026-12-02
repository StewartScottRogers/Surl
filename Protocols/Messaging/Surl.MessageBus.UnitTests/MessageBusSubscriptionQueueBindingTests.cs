namespace Surl.MessageBus;

/// <summary>
/// The bindings of a subscription queue (BL-2164; ADR-0146, Amendment 13): one filter, bound first
/// by a connection that declared the queue naming its description, and no unbind.
/// </summary>
[TestClass]
public sealed class MessageBusSubscriptionQueueBindingTests
{
    private const string Queue = "subscription-queue";
    private const string Description = "described";
    private const string Filter = "sport/+";

    private readonly MessageBus bus = new(new SettableTimeProvider());

    [TestMethod]
    [DataRow(true, DisplayName = "by its declarer")]
    [DataRow(false, DisplayName = "by another connection")]
    public void BindQueue_ASecondFilterOnADescribedQueue_IsAccessDeniedAndChangesNothing(bool byDeclarer)
    {
        using var declarer = bus.Connect();
        DeclareAndBind(declarer);
        using var other = bus.Connect();

        var bound = (byDeclarer ? declarer : other).BindQueue(Queue, "secrets");

        Assert.AreEqual(MessageBusOutcome.AccessDenied, bound);
        Assert.AreEqual(0, QueuedBy(declarer, "secrets"));
        Assert.AreEqual(1, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "by its declarer")]
    [DataRow(false, DisplayName = "by another connection")]
    public void BindQueue_TheFilterADescribedQueueHas_SucceedsAndCopiesOnce(bool byDeclarer)
    {
        using var declarer = bus.Connect();
        DeclareAndBind(declarer);
        using var other = bus.Connect();

        var bound = (byDeclarer ? declarer : other).BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.Succeeded, bound);
        Assert.AreEqual(1, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    [DataRow(true, Filter, DisplayName = "its filter, by its declarer")]
    [DataRow(false, Filter, DisplayName = "its filter, by another connection")]
    [DataRow(true, "news", DisplayName = "a filter it lacks")]
    public void UnbindQueue_ADescribedQueue_IsAccessDeniedAndKeepsItsFilter(bool byDeclarer, string filter)
    {
        using var declarer = bus.Connect();
        DeclareAndBind(declarer);
        using var other = bus.Connect();

        var unbound = (byDeclarer ? declarer : other).UnbindQueue(Queue, filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, unbound);
        Assert.AreEqual(1, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    public void UnbindQueue_ADescribedQueueWithNoFilter_IsAccessDenied()
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue, subscriptionDescription: Description);

        var unbound = declarer.UnbindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, unbound);
    }

    [TestMethod]
    public void BindQueue_TheFirstFilterFromAnEarlierDeclarerAfterAnotherRedeclared_Succeeds()
    {
        using var first = bus.Connect();
        using var second = bus.Connect();
        first.DeclareQueue(Queue, subscriptionDescription: Description);
        second.DeclareQueue(Queue, subscriptionDescription: Description);

        var boundByFirst = first.BindQueue(Queue, Filter);
        var boundBySecond = second.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.Succeeded, boundByFirst);
        Assert.AreEqual(MessageBusOutcome.Succeeded, boundBySecond);
        Assert.AreEqual(1, QueuedBy(first, "sport/chess"));
    }

    [TestMethod]
    public void BindQueue_TheFirstFilterFromARedeclarerAfterTheMakerClosed_Succeeds()
    {
        var maker = bus.Connect();
        maker.DeclareQueue(Queue, subscriptionDescription: Description);
        using var redeclarer = bus.Connect();
        redeclarer.DeclareQueue(Queue, subscriptionDescription: Description);
        maker.Dispose();

        var bound = redeclarer.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.Succeeded, bound);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "no declare")]
    [DataRow(true, DisplayName = "a declare naming no description")]
    public void BindQueue_TheFirstFilterFromAConnectionThatNeverNamedTheDescription_IsAccessDeniedAndCopiesNothing(bool declaresWithNone)
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue, subscriptionDescription: Description);
        using var other = bus.Connect();
        if (declaresWithNone)
        {
            Assert.AreEqual(MessageBusOutcome.Succeeded, other.DeclareQueue(Queue).Outcome);
        }

        var bound = other.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, bound);
        Assert.AreEqual(0, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    public void BindQueue_TheFirstFilterAfterARefusedRedeclare_IsAccessDenied()
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue, subscriptionDescription: Description);
        using var other = bus.Connect();
        Assert.AreEqual(MessageBusOutcome.QueueDescriptionDiffers, other.DeclareQueue(Queue, subscriptionDescription: "another").Outcome);

        var bound = other.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, bound);
    }

    [TestMethod]
    public void BindQueue_ADeclarerOfAQueueSinceDeletedAndMadeAgain_IsAccessDenied()
    {
        using var earlier = bus.Connect();
        earlier.DeclareQueue(Queue, subscriptionDescription: Description);
        using var later = bus.Connect();
        later.DeleteQueue(Queue);
        later.DeclareQueue(Queue, subscriptionDescription: Description);

        var bound = earlier.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, bound);
    }

    [TestMethod]
    public void BindQueue_AfterARestoreGivesAnotherDescription_TakesOnlyANewDeclareOfIt()
    {
        using var connection = bus.Connect();
        connection.DeclareQueue(Queue, subscriptionDescription: "older");
        var snapshot = bus.TakeSnapshot();
        connection.DeleteQueue(Queue);
        connection.DeclareQueue(Queue, subscriptionDescription: "newer");
        bus.Restore(snapshot);

        var boundBefore = connection.BindQueue(Queue, Filter);
        connection.DeclareQueue(Queue, subscriptionDescription: "older");
        var boundAfter = connection.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, boundBefore);
        Assert.AreEqual(MessageBusOutcome.Succeeded, boundAfter);
    }

    [TestMethod]
    public void BindQueue_ADeclarerAfterARestoreKeepingTheDescription_Succeeds()
    {
        using var connection = bus.Connect();
        connection.DeclareQueue(Queue, subscriptionDescription: Description);
        bus.Restore(bus.TakeSnapshot());

        var bound = connection.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.Succeeded, bound);
    }

    [TestMethod]
    public async Task BindQueue_ADescribedQueueLoadedWithNoFilter_IsBoundOnlyAfterADeclare()
    {
        var fixture = new PersistedBusFixture();
        fixture.WriteDescribedQueueIndex(Queue, Description);
        var loaded = await fixture.LoadBusAsync();
        using var connection = loaded.Connect();

        var boundBefore = connection.BindQueue(Queue, Filter);
        connection.DeclareQueue(Queue, new BusQueueFlags(Durable: true), Description);
        var boundAfter = connection.BindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.AccessDenied, boundBefore);
        Assert.AreEqual(MessageBusOutcome.Succeeded, boundAfter);
    }

    [TestMethod]
    public async Task BindAndUnbindQueue_ADescribedQueueLoadedWithSeveralFilters_TakeOnlyABindOfOneItHas()
    {
        var fixture = new PersistedBusFixture();
        fixture.WriteDescribedQueueIndex(Queue, Description, Filter, "news");
        var loaded = await fixture.LoadBusAsync();
        using var connection = loaded.Connect();
        connection.DeclareQueue(Queue, new BusQueueFlags(Durable: true), Description);

        var had = connection.BindQueue(Queue, "news");
        var further = connection.BindQueue(Queue, "secrets");
        var unbound = connection.UnbindQueue(Queue, "news");

        Assert.AreEqual(MessageBusOutcome.Succeeded, had);
        Assert.AreEqual(MessageBusOutcome.AccessDenied, further);
        Assert.AreEqual(MessageBusOutcome.AccessDenied, unbound);
        loaded.Publish(new BusMessage("news", "kept"u8.ToArray()));
        loaded.Publish(new BusMessage("secrets", "other"u8.ToArray()));
        Assert.AreEqual(1, connection.InspectQueue(Queue).ReadyMessageCount);
    }

    [TestMethod]
    public void BindAndUnbindQueue_AnotherConnectionsExclusiveDescribedQueueOrNone_AreRefusedForThatFirst()
    {
        using var owner = bus.Connect();
        owner.DeclareQueue(Queue, new BusQueueFlags(Exclusive: true), Description);
        owner.BindQueue(Queue, Filter);
        using var other = bus.Connect();

        Assert.AreEqual(MessageBusOutcome.QueueLocked, other.BindQueue(Queue, "secrets"));
        Assert.AreEqual(MessageBusOutcome.QueueLocked, other.UnbindQueue(Queue, Filter));
        Assert.AreEqual(MessageBusOutcome.UnknownQueue, other.BindQueue("missing", Filter));
        Assert.AreEqual(MessageBusOutcome.UnknownQueue, other.UnbindQueue("missing", Filter));
        Assert.AreEqual(MessageBusOutcome.InvalidFilter, other.UnbindQueue(Queue, "##"));
    }

    [TestMethod]
    public void BindAndUnbindQueue_AQueueWithNoDescription_BindAndUnbindForAnyConnection()
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue);
        using var other = bus.Connect();

        var first = other.BindQueue(Queue, Filter);
        var second = other.BindQueue(Queue, "news");
        var unbound = other.UnbindQueue(Queue, Filter);

        Assert.AreEqual(MessageBusOutcome.Succeeded, first);
        Assert.AreEqual(MessageBusOutcome.Succeeded, second);
        Assert.AreEqual(MessageBusOutcome.Succeeded, unbound);
        Assert.AreEqual(0, QueuedBy(declarer, "sport/chess"));
        Assert.AreEqual(1, QueuedBy(declarer, "news"));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "no description")]
    [DataRow("another", DisplayName = "another description")]
    public void BindSubscriptionQueue_AQueueWithoutThisDescription_IsRefusedAndStaysUnbound(string? carried)
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue, subscriptionDescription: carried);

        var bound = declarer.BindSubscriptionQueue(Queue, Filter, Description);

        Assert.AreEqual(MessageBusOutcome.QueueDescriptionDiffers, bound);
        Assert.AreEqual(0, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    public void BindSubscriptionQueue_AQueueWithThisDescription_IsBound()
    {
        using var declarer = bus.Connect();
        declarer.DeclareQueue(Queue, subscriptionDescription: Description);

        var bound = declarer.BindSubscriptionQueue(Queue, Filter, Description);

        Assert.AreEqual(MessageBusOutcome.Succeeded, bound);
        Assert.AreEqual(1, QueuedBy(declarer, "sport/chess"));
    }

    [TestMethod]
    public void BindSubscriptionQueue_ANullArgument_Throws()
    {
        using var declarer = bus.Connect();

        Assert.ThrowsExactly<ArgumentNullException>(() => declarer.BindSubscriptionQueue(null!, Filter, Description));
        Assert.ThrowsExactly<ArgumentNullException>(() => declarer.BindSubscriptionQueue(Queue, null!, Description));
        Assert.ThrowsExactly<ArgumentNullException>(() => declarer.BindSubscriptionQueue(Queue, Filter, null!));
    }
    private static void DeclareAndBind(BusConnection connection)
    {
        Assert.AreEqual(MessageBusOutcome.Succeeded, connection.DeclareQueue(Queue, subscriptionDescription: Description).Outcome);
        Assert.AreEqual(MessageBusOutcome.Succeeded, connection.BindQueue(Queue, Filter));
    }

    // How many copies a publish on the topic puts into the test's queue.
    private int QueuedBy(BusConnection connection, string topic)
    {
        var before = connection.InspectQueue(Queue).ReadyMessageCount;
        bus.Publish(new BusMessage(topic, "sent"u8.ToArray()));
        return connection.InspectQueue(Queue).ReadyMessageCount - before;
    }
}
