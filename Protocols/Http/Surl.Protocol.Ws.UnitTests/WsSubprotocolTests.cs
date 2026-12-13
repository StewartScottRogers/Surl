using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using static Surl.Protocol.Ws.ClientFrames;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// Negotiating <c>Sec-WebSocket-Protocol</c> (RFC 6455 sections 1.9, 4.1, 4.2.2 and 11.3.4;
/// ADR-0225 decision 2) on the recorded upgrade request of upstream curl 8.21.0, with the offer
/// field added the way <c>curl -H "Sec-WebSocket-Protocol: ..."</c> adds it. BL-2771 pins the bytes
/// upstream curl itself sends for such a field.
/// </summary>
[TestClass]
public sealed class WsSubprotocolTests
{
    private const string OfferA = "Connection: Upgrade\r\nSec-WebSocket-Protocol: a, b\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Offer_OfAAndBWithBServed_Gets101NamingBAndTheHandlerAnswers()
    {
        var handler = new RecordingSubprotocol("b");

        var run = await ServeAsync(OfferA, [handler], [Masked(0x81, "hello"), Close(1000)]);

        Assert.AreEqual(
            Recorded101Head.Replace("\r\n\r\n", "\r\nSec-WebSocket-Protocol: b\r\n\r\n", StringComparison.Ordinal) + "\x81\x08reply:b:" + "\x88\x02\x03\xE8",
            Latin1(run.Connection.WrittenBytes));
        CollectionAssert.AreEqual(new[] { "hello" }, handler.Received.ToArray());
        Assert.Contains("WebSocket upgrade accepted for /chat, speaking b", run.Log.Notes);
    }

    [TestMethod]
    public async Task Offer_NamesTheFirstInTheClientsOrder_WhateverTheServersOrder()
    {
        var run = await ServeAsync(OfferA, [new RecordingSubprotocol("b"), new RecordingSubprotocol("a")], [Close(1000)]);

        Assert.Contains("Sec-WebSocket-Protocol: a\r\n", Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Offer_ChosenSubprotocol_ReplacesTheFileAtAPathThatDoesNotExist()
    {
        var request = Latin1Bytes(RecordedUpgradeRequest().Replace("GET /chat", "GET /nothing-here", StringComparison.Ordinal)
            .Replace("Connection: Upgrade\r\n", OfferA, StringComparison.Ordinal));
        var connection = new InMemoryConnection([request, Close(1000)]);

        await WithinTimeout(Server([new RecordingSubprotocol("a")]).ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken)));

        Assert.StartsWith("HTTP/1.1 101 ", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Offer_ChosenSubprotocol_ReplacesTheEchoToo()
    {
        var run = await ServeAsync(OfferA, [new RecordingSubprotocol("a")], [Masked(0x81, "x"), Close(1000)], echoes: true);

        Assert.DoesNotContain("\x81\x01x", Latin1(run.Connection.WrittenBytes));
        Assert.Contains("\x81\x08reply:a:", Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Offer_OfNothingServed_Gets101WithoutTheFieldAndTheFileAtThePath()
    {
        var run = await ServeAsync(OfferA, [new RecordingSubprotocol("c")]);

        Assert.AreEqual(Recorded101Response, Latin1(run.Connection.WrittenBytes));
        var negotiated = run.Events.Events.OfType<WebSocketSubprotocolEvent>().Single();
        Assert.AreEqual(string.Empty, negotiated.Subprotocol);
        CollectionAssert.AreEqual(new[] { "a", "b" }, negotiated.Offered!.ToArray());
    }

    [TestMethod]
    public async Task Offer_OfNothingServed_WithEchoOn_Echoes()
    {
        var run = await ServeAsync(OfferA, [new RecordingSubprotocol("c")], [Masked(0x81, "hi"), Close(1000)], echoes: true);

        Assert.AreEqual(Recorded101Head + "\x81\x02hi" + "\x88\x02\x03\xE8", Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task NoOffer_WithSubprotocolsServed_Gets101WithoutTheFieldAndTheFile()
    {
        var run = await ServeAsync(string.Empty, [new RecordingSubprotocol("a")]);

        Assert.AreEqual(Recorded101Response, Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("a,,b")]
    [DataRow("two words")]
    [DataRow("")]
    public async Task MalformedField_WithSubprotocolsServed_IsRefused400(string value)
    {
        var request = RecordedUpgradeRequestWith("Connection: Upgrade\r\n", $"Connection: Upgrade\r\nSec-WebSocket-Protocol: {value}\r\n");
        var connection = new InMemoryConnection([request]);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Server([new RecordingSubprotocol("a")]).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken)));

        Assert.AreEqual(Refusal("400 Bad Request"), Latin1(connection.WrittenBytes));
        Assert.Contains("WebSocket upgrade refused: 400 Bad Request: Sec-WebSocket-Protocol is not a comma-separated list of tokens; closed.", log.Notes);
    }

    [TestMethod]
    public async Task MalformedField_WithNoSubprotocolsServed_IsIgnoredAsBefore()
    {
        var run = await ServeAsync("Connection: Upgrade\r\nSec-WebSocket-Protocol: a,,b\r\n", []);

        Assert.AreEqual(Recorded101Response, Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Required_OfNothingServed_IsRefused400NamingTheOfferInTheLog()
    {
        var request = RecordedUpgradeRequestWith("Connection: Upgrade\r\n", OfferA);
        var connection = new InMemoryConnection([request]);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Server([new RecordingSubprotocol("c")], required: true).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken)));

        Assert.AreEqual(Refusal("400 Bad Request"), Latin1(connection.WrittenBytes));
        Assert.Contains("WebSocket upgrade refused: 400 Bad Request: the offer (a, b) names no subprotocol this server speaks; closed.", log.Notes);
    }

    [TestMethod]
    public async Task Required_WithAServedNameOffered_IsUpgraded()
    {
        var run = await ServeAsync(OfferA, [new RecordingSubprotocol("a")], [Close(1000)], required: true);

        Assert.StartsWith("HTTP/1.1 101 ", Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task NoSubprotocolsConfigured_OfferIsIgnoredAndTheFileIsSent()
    {
        var run = await ServeAsync(OfferA, []);

        Assert.AreEqual(Recorded101Response, Latin1(run.Connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Negotiated_IsPublishedBeforeThe101IsWritten_WithTheOfferTheChoiceAndTheScheme()
    {
        var order = new WrittenBytesAtPublish();
        var connection = new InMemoryConnection([Latin1Bytes(RecordedUpgradeRequest().Replace("Connection: Upgrade\r\n", OfferA, StringComparison.Ordinal)), Close(1000)]);
        order.Connection = connection;
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = order };

        await WithinTimeout(Server([new RecordingSubprotocol("b")]).ServeAsync(connection, context));

        Assert.HasCount(2, order.Published);
        Assert.IsInstanceOfType<WebSocketOpenedEvent>(order.Published[1].Event);
        var published = order.Published[0];
        Assert.AreEqual(0, published.BytesWritten);
        Assert.AreEqual(
            new WebSocketSubprotocolEvent(1, "ws", null, WebSocketSubprotocolPhase.Negotiated, "b", ["a", "b"], string.Empty, string.Empty, string.Empty).Subprotocol,
            ((WebSocketSubprotocolEvent)published.Event).Subprotocol);
        Assert.AreEqual(1, ((WebSocketSubprotocolEvent)published.Event).ExchangeId);
        Assert.AreEqual("ws", ((WebSocketSubprotocolEvent)published.Event).Scheme);
    }

    [TestMethod]
    public async Task Negotiated_WithNoOffer_IsPublishedWithNoNamesAndNoChoice()
    {
        var run = await ServeAsync(string.Empty, []);

        var negotiated = run.Events.Events.OfType<WebSocketSubprotocolEvent>().Single();
        Assert.AreEqual(WebSocketSubprotocolPhase.Negotiated, negotiated.Phase);
        Assert.AreEqual(string.Empty, negotiated.Subprotocol);
        Assert.IsEmpty(negotiated.Offered!.ToList());
    }

    [TestMethod]
    public async Task Negotiated_WithAChosenCloseRule_IsPublishedWithNoChoice()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Reply = "1013 try later" };
        var connection = new InMemoryConnection([Latin1Bytes(RecordedUpgradeRequest().Replace("Connection: Upgrade\r\n", OfferA, StringComparison.Ordinal))]);
        var events = new RecordingSurlEventPublisher();
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events, Faults = new ScriptedFaultPlan(rule) };

        await WithinTimeout(Server([new RecordingSubprotocol("a")]).ServeAsync(connection, context));

        var negotiated = events.Events.OfType<WebSocketSubprotocolEvent>().Single();
        Assert.AreEqual(string.Empty, negotiated.Subprotocol);
        CollectionAssert.AreEqual(new[] { "a", "b" }, negotiated.Offered!.ToArray());
        Assert.DoesNotContain("Sec-WebSocket-Protocol", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Session_IsToldItsConnection_AndRedactsTheMessagesItIsGiven()
    {
        var handler = new RecordingSubprotocol("a");

        await ServeAsync(OfferA, [handler], [Close(1000)]);

        Assert.AreEqual("ws", handler.Context!.Scheme);
        Assert.AreEqual(1, handler.Context.ExchangeId);
        Assert.IsNull(handler.Context.Account);
        Assert.AreEqual("redacted:x", handler.Session!.RedactMessage("x"));
    }

    [TestMethod]
    public void New_NullSubprotocols_Throws()
    {
        var store = new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions());

        Assert.ThrowsExactly<ArgumentNullException>(() => new WsProtocolServer(store, new AnonymousAuthenticationPolicy(), false, null!, false));
    }

    private static WsProtocolServer Server(IEnumerable<IWebSocketSubprotocol> subprotocols, bool echoes = false, bool required = false) => new(
        new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions()),
        new AnonymousAuthenticationPolicy(),
        echoes,
        new WebSocketSubprotocolSet(subprotocols),
        required);

    private async Task<(InMemoryConnection Connection, RecordingExchangeLog Log, RecordingSurlEventPublisher Events)> ServeAsync(
        string connectionAndOfferFields, IEnumerable<IWebSocketSubprotocol> subprotocols, byte[][]? clientFrames = null, bool echoes = false, bool required = false)
    {
        var request = connectionAndOfferFields.Length == 0
            ? Latin1Bytes(RecordedUpgradeRequest())
            : RecordedUpgradeRequestWith("Connection: Upgrade\r\n", connectionAndOfferFields);
        var connection = new InMemoryConnection([request, .. (clientFrames ?? []).Select(frame => new ReadOnlyMemory<byte>(frame))]);
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var context = Context(log, new ManualTimeProvider(Now), TestContext.CancellationToken) with { Events = events };

        await WithinTimeout(Server(subprotocols, echoes, required).ServeAsync(connection, context));

        return (connection, log, events);
    }

    // Answers every text message with "reply:<name>:" so a test sees which subprotocol ran.
    private sealed class RecordingSubprotocol(string name) : IWebSocketSubprotocol
    {
        public List<string> Received { get; } = [];

        public WebSocketSubprotocolContext? Context { get; private set; }

        public Session? Session { get; private set; }

        public string Name => name;

        public IWebSocketSubprotocolSession StartSession(WebSocketSubprotocolContext context)
        {
            Context = context;
            Session = new Session(this);

            return Session;
        }
    }

    private sealed class Session(RecordingSubprotocol owner) : IWebSocketSubprotocolSession
    {
        public async Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
        {
            owner.Received.Add(System.Text.Encoding.UTF8.GetString(message.Payload));
            await owner.Context!.Sender.SendTextAsync($"reply:{owner.Name}:");
        }

        public string RedactMessage(string text) => $"redacted:{text}";

        public int DisposedCount { get; private set; }

        public void Dispose() => DisposedCount++;
    }

    // Keeps each event with how many bytes the connection had been written when it was published.
    private sealed class WrittenBytesAtPublish : ISurlEventPublisher
    {
        public InMemoryConnection? Connection { get; set; }

        public List<(SurlEvent Event, int BytesWritten)> Published { get; } = [];

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => Published.Add((surlEvent, Connection!.WrittenBytes.Length));
    }
}
