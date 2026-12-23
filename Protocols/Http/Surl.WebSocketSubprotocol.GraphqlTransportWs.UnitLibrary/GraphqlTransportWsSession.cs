using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// One connection's <c>graphql-transport-ws</c> conversation (see <see cref="GraphqlTransportWsSubprotocol"/>).
/// </summary>
/// <remarks>
/// The exchange's loop calls <see cref="ReceiveMessageAsync"/> one message at a time. Messages the bus publishes arrive on the
/// publisher's thread, so they are queued and sent by one task of the session's own; the live operations they belong to are
/// held under <c>gate</c>.
/// </remarks>
internal sealed class GraphqlTransportWsSession : IWebSocketSubprotocolSession
{
    private const string DefaultTopic = "graphql";

    private readonly WebSocketSubprotocolContext context;
    private readonly BusConnection busConnection;
    private readonly ITimer initialisationTimer;
    private readonly Lock gate = new();
    private readonly Dictionary<string, BusSubscription> streams = new(StringComparer.Ordinal);
    private readonly Channel<StreamedMessage> streamed = Channel.CreateUnbounded<StreamedMessage>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task pump;
    private bool initialisationReceived;
    private bool acknowledged;
    private int disposed;

    /// <summary>
    /// Starts the session and the clock for its <c>connection_init</c>.
    /// </summary>
    /// <param name="context">What the connection tells the session.</param>
    /// <param name="busConnection">The session's place on the bus; disposed with the session.</param>
    /// <param name="connectionInitWaitTimeout">The wait for <c>connection_init</c>, on the context's clock.</param>
    public GraphqlTransportWsSession(WebSocketSubprotocolContext context, BusConnection busConnection, TimeSpan connectionInitWaitTimeout)
    {
        this.context = context;
        this.busConnection = busConnection;
        pump = PumpAsync();
        initialisationTimer = context.TimeProvider.CreateTimer(
            _ => context.Sender.Close(GraphqlTransportWsCloseCodes.ConnectionInitialisationTimeout, "Connection initialisation timeout"),
            null,
            connectionInitWaitTimeout,
            Timeout.InfiniteTimeSpan);
    }

    /// <summary>The task that sends queued bus messages; it ends with the session or when a write fails.</summary>
    public Task Pump => pump;

    /// <inheritdoc />
    public string RedactMessage(string text) => GraphqlTransportWsRedactor.Redact(text);

    /// <inheritdoc />
    public async Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Opcode != WebSocketOpcode.Text)
        {
            context.Sender.Close(GraphqlTransportWsCloseCodes.InvalidMessage, "Invalid message: it is not text");

            return;
        }

        var text = Encoding.UTF8.GetString(message.Payload);
        var reading = GraphqlTransportWsMessageReader.Read(text);
        Publish(WebSocketSubprotocolPhase.ReceivedMessage, reading.Message?.Type ?? string.Empty, reading.Message?.Id ?? string.Empty, RedactMessage(text));
        if (reading.Message is not { } received)
        {
            context.Sender.Close(GraphqlTransportWsCloseCodes.InvalidMessage, reading.Problem!);

            return;
        }

        await AnswerAsync(received);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        initialisationTimer.Dispose();
        streamed.Writer.TryComplete();
        lock (gate)
        {
            streams.Clear();
        }

        busConnection.Dispose();
    }

    private Task AnswerAsync(GraphqlTransportWsMessage received)
    {
        switch (received.Type)
        {
            case "connection_init":
                return AcknowledgeAsync();
            case "ping":
                return SendAsync("pong", string.Empty, GraphqlTransportWsMessages.Pong());
            case "pong":
                return Task.CompletedTask;
            case "subscribe":
                return SubscribeAsync(received.Id!, received.Operation!);
            case "complete":
                EndStream(received.Id!);

                return Task.CompletedTask;
            default:
                context.Sender.Close(GraphqlTransportWsCloseCodes.InvalidMessage, "Invalid message: a client does not send this type");

                return Task.CompletedTask;
        }
    }

    private Task AcknowledgeAsync()
    {
        if (initialisationReceived)
        {
            context.Sender.Close(GraphqlTransportWsCloseCodes.TooManyInitialisationRequests, "Too many initialisation requests");

            return Task.CompletedTask;
        }

        initialisationReceived = true;
        acknowledged = true;
        initialisationTimer.Dispose();

        return SendAsync("connection_ack", string.Empty, GraphqlTransportWsMessages.ConnectionAck());
    }

    private Task SubscribeAsync(string id, GraphqlTransportWsOperation operation)
    {
        if (!acknowledged)
        {
            context.Sender.Close(GraphqlTransportWsCloseCodes.Unauthorized, "Unauthorized");

            return Task.CompletedTask;
        }

        if (IsLive(id))
        {
            context.Sender.Close(GraphqlTransportWsCloseCodes.SubscriberAlreadyExists, GraphqlTransportWsCloseCodes.SubscriberAlreadyExistsReason(id));

            return Task.CompletedTask;
        }

        var topic = operation.OperationName ?? DefaultTopic;
        if (!IsGraphqlName(topic))
        {
            return SendErrorAsync(id, "The operation name is not a GraphQL name, so it names no topic");
        }

        return GraphqlOperationKind.IsSubscription(operation.Query) ? StreamAsync(id, topic) : AnswerSingleResultAsync(id, topic);
    }

    // A streaming operation: every message published on the topic from now on is a next.
    private Task StreamAsync(string id, string topic)
    {
        BusSubscribeResult result;
        lock (gate)
        {
            result = busConnection.Subscribe(topic, message => streamed.Writer.TryWrite(new StreamedMessage(id, message)));
            if (result.Subscription is { } subscription)
            {
                streams.Add(id, subscription);
            }
        }

        return result.Subscription is null ? SendErrorAsync(id, RefusalText(topic, result.Outcome)) : Task.CompletedTask;
    }

    // A query or mutation: the topic's retained message is its one result, then complete.
    private async Task AnswerSingleResultAsync(string id, string topic)
    {
        var result = busConnection.Subscribe(topic, IgnoreDelivery, includeRetained: true);
        if (result.Subscription is null)
        {
            await SendErrorAsync(id, RefusalText(topic, result.Outcome));

            return;
        }

        result.Subscription.Dispose();
        if (result.RetainedMessages.Count == 0 || await SendNextAsync(id, result.RetainedMessages[0]))
        {
            await SendAsync("complete", id, GraphqlTransportWsMessages.Complete(id));
        }
    }

    // The bus wants a delivery callback, and a single-result operation reads only what is retained: its subscription is
    // disposed in the same step, so no publish can reach it.
    [ExcludeFromCodeCoverage(Justification = "The subscription is disposed before anything can be published to it, so no fast test can make the bus call this.")]
    private static void IgnoreDelivery(BusMessage message)
    {
    }

    private static string RefusalText(string topic, MessageBusOutcome outcome) =>
        outcome == MessageBusOutcome.AccessDenied
            ? $"This account may not subscribe to {topic}"
            : $"The message bus refused the subscription to {topic}: {outcome}";

    // Sends the message as a next, or, when it is not a JSON object, as an error; true when a next went out.
    private async Task<bool> SendNextAsync(string id, BusMessage message)
    {
        var result = Encoding.UTF8.GetString(message.Payload.Span);
        if (!IsJsonObject(result))
        {
            await SendErrorAsync(id, $"The message on topic {message.Topic} is not a JSON object");

            return false;
        }

        await SendAsync("next", id, GraphqlTransportWsMessages.Next(id, result));

        return true;
    }

    private Task SendErrorAsync(string id, string message) => SendAsync("error", id, GraphqlTransportWsMessages.Error(id, message));

    private async Task SendAsync(string type, string id, string json)
    {
        // A message the connection did not take whole (a close was decided first) is not published as sent.
        if (await context.Sender.SendTextAsync(json) == WebSocketSendOutcome.TakenWhole)
        {
            Publish(WebSocketSubprotocolPhase.SentMessage, type, id, json);
        }
    }

    private void Publish(WebSocketSubprotocolPhase phase, string type, string id, string text) =>
        context.Events.Publish(new WebSocketSubprotocolEvent(
            context.ExchangeId, context.Scheme, context.Account, phase, GraphqlTransportWsSubprotocol.SubprotocolName, null, type, id, text));

    private bool IsLive(string id)
    {
        lock (gate)
        {
            return streams.ContainsKey(id);
        }
    }

    private void EndStream(string id)
    {
        BusSubscription? subscription;
        lock (gate)
        {
            streams.Remove(id, out subscription);
        }

        subscription?.Dispose();
    }

    private async Task PumpAsync()
    {
        try
        {
            await foreach (var message in streamed.Reader.ReadAllAsync())
            {
                await DeliverAsync(message);
            }
        }
        catch (Exception failure) when (failure is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The exchange ended under a send (its write was cancelled, failed or was disposed); there is nobody to send to.
        }
    }

    private async Task DeliverAsync(StreamedMessage streamedMessage)
    {
        if (IsLive(streamedMessage.Id) && !await SendNextAsync(streamedMessage.Id, streamedMessage.Message))
        {
            EndStream(streamedMessage.Id);
        }
    }

    private static bool IsJsonObject(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // GraphQL's Name: a letter or underscore, then letters, digits and underscores.
    private static bool IsGraphqlName(string name) =>
        name.Length > 0 && !char.IsAsciiDigit(name[0]) && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private sealed record StreamedMessage(string Id, BusMessage Message);
}
