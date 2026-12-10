using Surl.Content;
using Surl.Core;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Rtsp.PatternRandomNumberGenerator;
using static Surl.Protocol.Rtsp.RtspServerHarness;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// The RTSP server hands its exchange to the content store (ADR-0168, decision 5), so a rule scoped
/// by listener fires for its writes and the store changes it publishes name the exchange.
/// </summary>
[TestClass]
public sealed class RtspStoreExchangeTests
{
    private const string Announce = "ANNOUNCE rtsp://127.0.0.1:18554/rec.bin RTSP/1.0\r\nCSeq: 1\r\nContent-Length: 5\r\nContent-Type: application/sdp\r\n\r\nv=0\r\n";

    private const string SetupRecord = "SETUP rtsp://127.0.0.1:18554/rec.bin RTSP/1.0\r\nCSeq: 1\r\nTransport: RTP/AVP/TCP;unicast;interleaved=0-1;mode=record\r\n\r\n";

    private const string RecordRequest = "RECORD rtsp://127.0.0.1:18554/rec.bin RTSP/1.0\r\nCSeq: 2\r\nSession: " + SessionId + "\r\n\r\n";

    private const string TeardownRequest = "TEARDOWN rtsp://127.0.0.1:18554/rec.bin RTSP/1.0\r\nCSeq: 3\r\nSession: " + SessionId + "\r\n\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("rtsp://127.0.0.1:18554/", true)]
    [DataRow("rtsp://127.0.0.1:18555/", false)]
    public async Task Announce_OutOfSpaceRuleScopedToAListener_FiresOnlyForThatListener(string listener, bool isRefused)
    {
        var events = new RecordingSurlEventPublisher();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("oos", FaultKind.OutOfSpace) { Listener = listener });

        var (_, fired) = await ServeAnnounceAsync(events, plan);

        Assert.AreEqual(isRefused ? 1 : 0, fired);
    }

    [TestMethod]
    public async Task Announce_Written_PublishesTheStoreChangeNamingTheExchange()
    {
        var events = new RecordingSurlEventPublisher();

        await ServeAnnounceAsync(events, new FaultPlan());

        var change = events.Events.OfType<StoreChangedEvent>().Single(e => e.Change == StoreChange.Written);
        Assert.AreEqual(1L, change.ExchangeId);
    }

    [TestMethod]
    public async Task Announce_OutOfSpaceRule_Is503ServiceUnavailableAndStoresNothing()
    {
        var plan = new FaultPlan();
        plan.Add(new FaultRule("oos", FaultKind.OutOfSpace));

        var (connection, _) = await ServeAnnounceAsync(new RecordingSurlEventPublisher(), plan);

        Assert.AreEqual(ResponseHead("503 Service Unavailable", "1"), Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Teardown_OfARecordingAnOutOfSpaceRuleRefuses_Is503ServiceUnavailable()
    {
        var events = new RecordingSurlEventPublisher();
        var plan = new FaultPlan();
        plan.Add(new FaultRule("oos", FaultKind.OutOfSpace));
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Root);
        var store = new ContentStore(Root, fileSystem, new ContentExposureOptions { AllowUploads = true }, [], [], events, plan);
        var server = new RtspProtocolServer(store, new AnonymousAuthenticationPolicy(), new PatternRandomNumberGenerator());
        var connection = new InMemoryConnection([Ascii(SetupRecord + RecordRequest + TeardownRequest)]);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Faults = plan, Events = events };

        await server.ServeAsync(connection, context);

        var heads = RtspOutput.Heads(connection.WrittenBytes);
        Assert.StartsWith("RTSP/1.0 200 OK\r\nCSeq: 2\r\n", heads[1]);
        Assert.StartsWith("RTSP/1.0 503 Service Unavailable\r\nCSeq: 3\r\n", heads[2]);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(Root, "rec.bin")));
    }

    private async Task<(InMemoryConnection Connection, int Fired)> ServeAnnounceAsync(RecordingSurlEventPublisher events, FaultPlan plan)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(Root);
        var store = new ContentStore(Root, fileSystem, new ContentExposureOptions { AllowUploads = true }, [], [], events, plan);
        var server = new RtspProtocolServer(store, new AnonymousAuthenticationPolicy(), new PatternRandomNumberGenerator());
        var connection = new InMemoryConnection([Ascii(Announce)]);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Faults = plan, Events = events };

        await server.ServeAsync(connection, context);

        return (connection, events.Events.OfType<FaultAppliedEvent>().Count());
    }
}
