using System.Net;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ExchangeContextTests
{
    [TestMethod]
    public void Scheme_AnyContext_IsTheListenUrlsScheme()
    {
        var listenUrl = new ListenUrl("https", "localhost", 0).WithBoundPort(8443);
        var context = new ExchangeContext(
            1,
            listenUrl,
            new IPEndPoint(IPAddress.Loopback, 8443),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            TimeProvider.System,
            CancellationToken.None);

        var scheme = context.Scheme;

        Assert.AreEqual("https", scheme);
    }

    [TestMethod]
    public void TransportRemoteEndPoint_WithNoneSet_IsTheRemoteEndPoint()
    {
        var context = NewContext() with { RemoteEndPoint = new IPEndPoint(IPAddress.Parse("192.0.2.1"), 1) };

        Assert.AreEqual(context.RemoteEndPoint, context.TransportRemoteEndPoint);
    }

    [TestMethod]
    public void TransportRemoteEndPoint_CarriesTheRealPeerItWasGiven()
    {
        var realPeer = new IPEndPoint(IPAddress.Loopback, 50000);

        var context = NewContext() with { TransportRemoteEndPoint = realPeer };

        Assert.AreSame(realPeer, context.TransportRemoteEndPoint);
    }

    [TestMethod]
    public void Limits_DefaultsToExchangeLimitsDefault()
    {
        var context = NewContext();

        Assert.AreSame(ExchangeLimits.Default, context.Limits);
    }

    [TestMethod]
    public void Limits_CarriesTheLimitsItWasGiven()
    {
        var limits = new ExchangeLimits(TimeSpan.FromSeconds(5), 1, 2, 3, 4);

        var context = NewContext() with { Limits = limits };

        Assert.AreSame(limits, context.Limits);
    }

    [TestMethod]
    public void ShutdownToken_DefaultsToNone()
    {
        var context = NewContext();

        Assert.AreEqual(CancellationToken.None, context.ShutdownToken);
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    public void IsCancelledForALimit_IsTheExchangeCancelledWhileShutdownIsNot(
        bool isExchangeCancelled, bool isShutdown, bool expected)
    {
        var context = NewContext(new CancellationToken(isExchangeCancelled)) with
        {
            ShutdownToken = new CancellationToken(isShutdown),
        };

        Assert.AreEqual(expected, context.IsCancelledForALimit);
    }

    [TestMethod]
    public void RemoteEndPoint_UnnamedUnixSocketPeer_IsAUnixPeerWithNoIpAddress()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80)
        {
            UnixSocket = new UnixSocketAddress("/tmp/surl.sock", false),
        };

        var context = new ExchangeContext(
            1,
            listenUrl,
            new IPEndPoint(IPAddress.Loopback, 80),
            UnnamedUnixSocketPeer.Instance,
            new RecordingExchangeLog(),
            TimeProvider.System,
            CancellationToken.None);

        Assert.AreSame(UnnamedUnixSocketPeer.Instance, context.RemoteEndPoint);
        Assert.AreEqual(System.Net.Sockets.AddressFamily.Unix, context.RemoteEndPoint.AddressFamily);
        Assert.IsNotInstanceOfType<IPEndPoint>(context.RemoteEndPoint);
        Assert.AreEqual("unix peer", context.RemoteEndPoint.ToString());
        Assert.AreEqual("http", context.Scheme);
    }

    [TestMethod]
    public async Task EventsAndFaults_ContextCreatedWithoutThem_PublishesNothingAndFindsNoFault()
    {
        var context = NewContext();

        context.Events.Publish(new ExchangeEndedEvent(1, 3, 4));
        var rule = await context.Faults.FindAsync(new FaultPoint(FaultStage.Accept), CancellationToken.None);

        Assert.AreSame(DiscardingSurlEventPublisher.Instance, context.Events);
        Assert.IsFalse(context.Events.IsPublishingBytes);
        Assert.AreSame(EmptyFaultPlan.Instance, context.Faults);
        Assert.IsNull(rule);
    }

    [TestMethod]
    public void EventsAndFaults_CarryThePublisherAndPlanTheyWereGiven()
    {
        var events = new RecordingSurlEventPublisher();
        var faults = new ScriptedFaultPlan();

        var context = NewContext() with { Events = events, Faults = faults };

        Assert.AreSame(events, context.Events);
        Assert.AreSame(faults, context.Faults);
    }

    [TestMethod]
    public void Identifiers_ContextCreatedWithoutThem_IsTheCryptographicSourceAndFillsEveryByte()
    {
        var context = NewContext();
        var first = new byte[32];
        var second = new byte[32];

        context.Identifiers.NextBytes(first);
        context.Identifiers.NextBytes(second);

        Assert.AreSame(RandomNumberGeneratorIdentifierRandom.Instance, context.Identifiers);
        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void Identifiers_CarryTheSourceItWasGiven()
    {
        var identifiers = new FixedByteIdentifierRandom();

        var bytes = new byte[2];

        var context = NewContext() with { Identifiers = identifiers };
        context.Identifiers.NextBytes(bytes);

        Assert.AreSame(identifiers, context.Identifiers);
        CollectionAssert.AreEqual(new byte[] { 0x2A, 0x2A }, bytes);
    }

    [TestMethod]
    public void IdleClock_ContextCreatedWithoutOne_IsTheNoIdleClockWhosePauseAndRestartDoNothing()
    {
        var context = NewContext();

        context.IdleClock.Pause();
        context.IdleClock.Restart();

        Assert.AreSame(NoIdleClock.Instance, context.IdleClock);
    }

    [TestMethod]
    public void FirstHeadClockStartTimestamp_ContextCreatedWithoutIt_IsNull()
    {
        var context = NewContext();

        Assert.IsNull(context.FirstHeadClockStartTimestamp);
    }

    [TestMethod]
    public void GetFirstHeadTimeLeft_InfiniteHeadTimeoutAndAStartTimestamp_IsInfinite()
    {
        var clock = new ManuallyAdvancedTimestampTimeProvider();
        var context = NewTimedContext(clock, Timeout.InfiniteTimeSpan) with
        {
            FirstHeadClockStartTimestamp = clock.GetTimestamp(),
        };
        clock.Advance(TimeSpan.FromHours(1));

        var timeLeft = context.GetFirstHeadTimeLeft();

        Assert.AreEqual(Timeout.InfiniteTimeSpan, timeLeft);
    }

    [TestMethod]
    public void GetFirstHeadTimeLeft_NoStartTimestamp_IsTheWholeHeadTimeout()
    {
        var clock = new ManuallyAdvancedTimestampTimeProvider();
        var context = NewTimedContext(clock, TimeSpan.FromSeconds(7));
        clock.Advance(TimeSpan.FromSeconds(3));

        var timeLeft = context.GetFirstHeadTimeLeft();

        Assert.AreEqual(TimeSpan.FromSeconds(7), timeLeft);
    }

    [TestMethod]
    [DataRow(0, 7000)]
    [DataRow(3000, 4000)]
    [DataRow(6999, 1)]
    [DataRow(7000, 0)]
    [DataRow(9000, 0)]
    public void GetFirstHeadTimeLeft_TimeElapsedSinceTheStartTimestamp_IsTheHeadTimeoutLessItAndNeverBelowZero(
        int elapsedMilliseconds, int expectedMillisecondsLeft)
    {
        var clock = new ManuallyAdvancedTimestampTimeProvider();
        var context = NewTimedContext(clock, TimeSpan.FromSeconds(7)) with
        {
            FirstHeadClockStartTimestamp = clock.GetTimestamp(),
        };
        clock.Advance(TimeSpan.FromMilliseconds(elapsedMilliseconds));

        var timeLeft = context.GetFirstHeadTimeLeft();

        Assert.AreEqual(TimeSpan.FromMilliseconds(expectedMillisecondsLeft), timeLeft);
        Assert.AreEqual(TimeSpan.FromSeconds(7), context.Limits.HeadTimeout);
    }

    private static ExchangeContext NewTimedContext(TimeProvider timeProvider, TimeSpan headTimeout) =>
        NewContext() with
        {
            TimeProvider = timeProvider,
            Limits = new ExchangeLimits(headTimeout, 1, 2, 3, 4),
        };

    private static ExchangeContext NewContext() => NewContext(CancellationToken.None);

    private static ExchangeContext NewContext(CancellationToken cancellationToken) => new(
        1,
        new ListenUrl("http", "localhost", 0).WithBoundPort(8080),
        new IPEndPoint(IPAddress.Loopback, 8080),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        TimeProvider.System,
        cancellationToken);
}
