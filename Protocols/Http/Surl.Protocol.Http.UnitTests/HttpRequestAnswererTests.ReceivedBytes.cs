using Surl.Content;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>drop</c> rule with <c>after-received-bytes</c> cuts the request body (ADR-0221 decision 9, BL-2813).
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private static readonly byte[] TenBytes = "0123456789"u8.ToArray();

    [TestMethod]
    public async Task AnswerAsync_PutCutAfterReceivedBytes_DropsTheExchangeAndPublishesOneEvent()
    {
        var (_, store) = UploadStore();
        var events = new RecordingSurlEventPublisher();
        var log = new RecordingExchangeLog();
        var body = new UnitTestCopyingRequestBody(TenBytes);

        var answer = await CutUploadAnswerer(store, ReceivedBytesRule(6), events, log)
            .AnswerAsync(Request("PUT", "/up.bin", body), TestContext.CancellationToken);

        Assert.IsTrue(answer.DropsExchange);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Drop, FaultStage.Command, 1, "/up.bin"), events.Events.OfType<FaultAppliedEvent>().Single());
        Assert.Contains("PUT /up.bin: the request body was cut after 6 bytes received and the connection dropped, unanswered, by fault rule f1.", log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_PutCutAfterZeroReceivedBytes_DropsWithoutReadingTheBody()
    {
        var (_, store) = UploadStore();
        var events = new RecordingSurlEventPublisher();
        var body = new UnitTestCopyingRequestBody(TenBytes);

        var answer = await CutUploadAnswerer(store, ReceivedBytesRule(0), events, new RecordingExchangeLog())
            .AnswerAsync(Request("PUT", "/up.bin", body), TestContext.CancellationToken);

        Assert.IsTrue(answer.DropsExchange);
        Assert.AreEqual(0, body.CopyCount);
        Assert.HasCount(1, events.Events.OfType<FaultAppliedEvent>().ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_BodyShorterThanTheCount_IsServedAsWithoutTheRule()
    {
        var (_, store) = UploadStore();
        var events = new RecordingSurlEventPublisher();

        var answer = await CutUploadAnswerer(store, ReceivedBytesRule(11), events, new RecordingExchangeLog())
            .AnswerAsync(Request("PUT", "/up.bin", new UnitTestCopyingRequestBody(TenBytes)), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsFalse(answer.DropsExchange);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_RequestWithNoBody_IsNeverCut()
    {
        var (_, store) = UploadStore();
        var events = new RecordingSurlEventPublisher();
        var body = new UnitTestCopyingRequestBody([], isAnnounced: false);

        var answer = await CutUploadAnswerer(store, ReceivedBytesRule(0), events, new RecordingExchangeLog())
            .AnswerAsync(Request("PUT", "/empty.bin", body), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task AnswerAsync_IncompleteBodyUnderACountNotReached_IsRefusedAs400()
    {
        var (_, store) = UploadStore();
        var body = new UnitTestCopyingRequestBody(TenBytes, HttpRequestBodyDiscardOutcome.Incomplete);

        var answer = await CutUploadAnswerer(store, ReceivedBytesRule(11), new RecordingSurlEventPublisher(), new RecordingExchangeLog())
            .AnswerAsync(Request("PUT", "/up.bin", body), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsFalse(answer.DropsExchange);
    }

    private static ScriptedFaultPlan ReceivedBytesRule(long received) =>
        new(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, AfterReceivedBytes = received });

    private HttpRequestAnswerer CutUploadAnswerer(ContentStore store, ScriptedFaultPlan plan, RecordingSurlEventPublisher events, RecordingExchangeLog log)
    {
        var context = Context(log, new FixedTimeProvider(Now), TestContext.CancellationToken) with { Faults = plan, Events = events };

        return new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null));
    }
}
