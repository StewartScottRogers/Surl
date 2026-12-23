using System.Buffers.Binary;
using System.Text;
using System.Threading.Channels;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// One connection's <c>wamp.2.json</c> conversation as a Basic Profile broker (see <see cref="WampSubprotocol"/>).
/// </summary>
/// <remarks>
/// The exchange's loop calls <see cref="ReceiveMessageAsync"/> one message at a time. Messages the bus publishes arrive on the
/// publisher's thread, so they are queued and sent by one task of the session's own, each only after the <c>SUBSCRIBED</c> that
/// announces its subscription and never after the <c>UNSUBSCRIBED</c> that ends it.
/// </remarks>
internal sealed class WampSession : IWebSocketSubprotocolSession
{
    private const ushort NormalClose = 1000;
    private const ushort ProtocolErrorClose = 1002;
    private const ushort UnsupportedDataClose = 1003;
    private const ulong IdMask = (1UL << 53) - 1;

    private readonly WebSocketSubprotocolContext context;
    private readonly MessageBusStore bus;
    private readonly BusConnection busConnection;
    private readonly IIdentifierRandom random;
    private readonly Lock gate = new();
    private readonly SemaphoreSlim deliveryGate = new(1, 1);
    private readonly Dictionary<string, WampSubscription> subscriptionsByTopic = new(StringComparer.Ordinal);
    private readonly Dictionary<long, WampSubscription> subscriptionsById = [];
    private readonly Channel<StreamedEvent> streamed = Channel.CreateUnbounded<StreamedEvent>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task pump;
    private bool established;
    private int disposed;

    /// <summary>
    /// Starts the session.
    /// </summary>
    /// <param name="context">What the connection tells the session.</param>
    /// <param name="bus">The bus whose files a publication is written to.</param>
    /// <param name="busConnection">The session's place on the bus; disposed with the session.</param>
    /// <param name="random">The seeded source of the session, subscription and publication ids.</param>
    public WampSession(WebSocketSubprotocolContext context, MessageBusStore bus, BusConnection busConnection, IIdentifierRandom random)
    {
        this.context = context;
        this.bus = bus;
        this.busConnection = busConnection;
        this.random = random;
        pump = PumpAsync();
    }

    /// <summary>The task that sends queued bus messages; it ends with the session or when a write fails.</summary>
    public Task Pump => pump;

    /// <inheritdoc />
    public string RedactMessage(string text) => WampRedactor.Redact(text);

    /// <inheritdoc />
    public async Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Opcode != WebSocketOpcode.Text)
        {
            await AbortAsync("A wamp.2.json message is a text message", UnsupportedDataClose);

            return;
        }

        var text = Encoding.UTF8.GetString(message.Payload);
        var reading = WampMessageReader.Read(text);
        Publish(WebSocketSubprotocolPhase.ReceivedMessage, reading.Message?.TypeName ?? string.Empty, reading.Message?.MessageId ?? string.Empty, RedactMessage(text));
        if (reading.Message is not { } received)
        {
            await AbortAsync(reading.Problem!, ProtocolErrorClose);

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

        streamed.Writer.TryComplete();
        lock (gate)
        {
            subscriptionsByTopic.Clear();
            subscriptionsById.Clear();
        }

        busConnection.Dispose();
    }

    private Task AnswerAsync(WampMessage received)
    {
        if (received is WampAbort)
        {
            context.Sender.Close(NormalClose, "The client aborted the session");

            return Task.CompletedTask;
        }

        if (!established)
        {
            return received is WampHello hello ? WelcomeAsync(hello) : AbortAsync("The first message must be HELLO", ProtocolErrorClose);
        }

        return received switch
        {
            WampGoodbye => GoodbyeAsync(),
            WampSubscribe subscribe => SubscribeAsync(subscribe),
            WampUnsubscribe unsubscribe => UnsubscribeAsync(unsubscribe),
            WampPublish publish => PublishAsync(publish),
            WampDealerRequest dealerRequest => RefuseDealerRequestAsync(dealerRequest),
            WampHello => AbortAsync("Received HELLO message after session was established.", ProtocolErrorClose),
            _ => AbortAsync($"A client does not send a {received.TypeName} message to a broker", ProtocolErrorClose),
        };
    }

    private async Task WelcomeAsync(WampHello hello)
    {
        if (!WampUris.IsLooseUri(hello.Realm))
        {
            await AbortAsync("The realm is not a URI", ProtocolErrorClose, WampUris.InvalidUri);

            return;
        }

        established = true;
        var session = NextId();
        await SendAsync("WELCOME", Show(session), WampMessages.Welcome(session));
    }

    private async Task GoodbyeAsync()
    {
        await SendAsync("GOODBYE", string.Empty, WampMessages.Goodbye(WampUris.GoodbyeAndOut));
        context.Sender.Close(NormalClose, WampUris.GoodbyeAndOut);
    }

    // The broker serves no dealer role: a call has no procedure, a register is not allowed and no registration exists to end.
    private Task RefuseDealerRequestAsync(WampDealerRequest request)
    {
        var error = request.TypeCode switch
        {
            WampMessageTypes.Unregister => WampUris.NoSuchRegistration,
            _ when !WampUris.IsLooseUri(request.Procedure) => WampUris.InvalidUri,
            WampMessageTypes.Call => WampUris.NoSuchProcedure,
            _ => WampUris.NotAuthorized,
        };

        return ErrorAsync(request.TypeCode, request.Request, error);
    }

    private async Task SubscribeAsync(WampSubscribe request)
    {
        if (CanonicalTopicOf(request.Topic) is not { } topic)
        {
            await ErrorAsync(request.TypeCode, request.Request, WampUris.InvalidUri);

            return;
        }

        WampSubscription? existing;
        lock (gate)
        {
            subscriptionsByTopic.TryGetValue(topic, out existing);
        }

        if (existing is not null)
        {
            await SendAsync("SUBSCRIBED", request.MessageId, WampMessages.Subscribed(request.Request, existing.Id));

            return;
        }

        await SubscribeToBusAsync(request, topic);
    }

    private async Task SubscribeToBusAsync(WampSubscribe request, string topic)
    {
        var subscription = new WampSubscription(NextId(), topic);
        BusSubscribeResult result;
        lock (gate)
        {
            result = busConnection.Subscribe(topic, message => streamed.Writer.TryWrite(new StreamedEvent(subscription, message)), noLocal: true);
            if (result.Subscription is { } busSubscription)
            {
                subscription.Bus = busSubscription;
                subscriptionsByTopic.Add(topic, subscription);
                subscriptionsById.Add(subscription.Id, subscription);
            }
        }

        if (result.Subscription is null)
        {
            await ErrorAsync(request.TypeCode, request.Request, WampUris.ReasonFor(result.Outcome));

            return;
        }

        try
        {
            await SendAsync("SUBSCRIBED", request.MessageId, WampMessages.Subscribed(request.Request, subscription.Id));
        }
        finally
        {
            subscription.Announced.TrySetResult();
        }
    }

    private async Task UnsubscribeAsync(WampUnsubscribe request)
    {
        await deliveryGate.WaitAsync();
        try
        {
            WampSubscription? removed;
            lock (gate)
            {
                subscriptionsById.Remove(request.Subscription, out removed);
                if (removed is not null)
                {
                    subscriptionsByTopic.Remove(removed.Topic);
                }
            }

            if (removed is null)
            {
                await ErrorAsync(request.TypeCode, request.Request, WampUris.NoSuchSubscription);

                return;
            }

            removed.Bus!.Dispose();
            await SendAsync("UNSUBSCRIBED", request.MessageId, WampMessages.Unsubscribed(request.Request));
        }
        finally
        {
            deliveryGate.Release();
        }
    }

    private async Task PublishAsync(WampPublish request)
    {
        if (CanonicalTopicOf(request.Topic) is not { } topic)
        {
            await RefusePublishAsync(request, WampUris.InvalidUri);

            return;
        }

        var publication = NextId();
        var result = busConnection.Publish(WampEventPayloads.ToBusMessage(topic, request, publication));
        if (result.Outcome != MessageBusOutcome.Succeeded)
        {
            await RefusePublishAsync(request, WampUris.ReasonFor(result.Outcome));

            return;
        }

        // Written before PUBLISHED says the broker took it.
        await SaveBusAsync();
        if (request.Acknowledge)
        {
            await SendAsync("PUBLISHED", request.MessageId, WampMessages.Published(request.Request, publication));
        }
    }

    // ADR-0100 decision 3.7: a failed write is noted; the message stays in memory and serving goes on.
    private async Task SaveBusAsync()
    {
        // Never cancelled: a publication received as the server stops is written before the exchange ends.
        var saved = await bus.SaveChangesAsync(CancellationToken.None);
        if (saved.Outcome != MessageBusOutcome.Succeeded)
        {
            context.Log.Note($"The message bus could not save its files ({saved.FailureMessage}); the change is kept in memory.");
        }
    }

    // An unacknowledged publication is answered with nothing, whether or not it worked ("PUBLISH").
    private Task RefusePublishAsync(WampPublish request, string error) => request.Acknowledge ? ErrorAsync(request.TypeCode, request.Request, error) : Task.CompletedTask;

    private Task ErrorAsync(int requestType, long request, string error) =>
        SendAsync("ERROR", Show(request), WampMessages.Error(requestType, request, error));

    // A topic is a loose URI whose words the bus can name as AMQP routing keys name them ("." becomes the level separator).
    private static string? CanonicalTopicOf(string topic)
    {
        if (!WampUris.IsLooseUri(topic))
        {
            return null;
        }

        var mapping = AmqpTopicExchangeNames.ToCanonicalTopic(topic);

        return mapping.IsMapped ? mapping.Name : null;
    }

    // ABORT, then the close that drops the transport ("Protocol Errors", step 3); no more is written once the close is decided.
    private async Task AbortAsync(string message, ushort closeCode, string reason = WampUris.ProtocolViolation)
    {
        await SendAsync("ABORT", string.Empty, WampMessages.Abort(reason, message));
        context.Sender.Close(closeCode, reason);
    }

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
            context.ExchangeId, context.Scheme, context.Account, phase, WampSubprotocol.SubprotocolName, null, type, id, text));

    // An id drawn at random from [1, 2^53] ("IDs"), from the seeded source.
    private long NextId()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        random.NextBytes(bytes);

        return (long)((BinaryPrimitives.ReadUInt64LittleEndian(bytes) & IdMask) + 1);
    }

    private static string Show(long id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private bool IsLive(WampSubscription subscription)
    {
        lock (gate)
        {
            return subscriptionsById.TryGetValue(subscription.Id, out var live) && live == subscription;
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            await foreach (var queued in streamed.Reader.ReadAllAsync())
            {
                await DeliverAsync(queued);
            }
        }
        catch (Exception failure) when (failure is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The exchange ended under a send (its write was cancelled, failed or was disposed); there is nobody to send to.
        }
    }

    private async Task DeliverAsync(StreamedEvent queued)
    {
        await queued.Subscription.Announced.Task;
        await deliveryGate.WaitAsync();
        try
        {
            if (IsLive(queued.Subscription))
            {
                var publication = WampEventPayloads.PublicationOf(queued.Message) ?? NextId();
                var json = WampMessages.Event(
                    queued.Subscription.Id, publication, WampEventPayloads.ArgumentsOf(queued.Message), WampEventPayloads.ArgumentsKwOf(queued.Message));
                await SendAsync("EVENT", Show(queued.Subscription.Id), json);
            }
        }
        finally
        {
            deliveryGate.Release();
        }
    }

    private sealed record StreamedEvent(WampSubscription Subscription, BusMessage Message);
}

/// <summary>
/// One subscription of a session: the id the client was given, its place on the bus, and whether its <c>SUBSCRIBED</c> is sent.
/// </summary>
/// <param name="Id">The subscription id.</param>
/// <param name="Topic">The canonical topic the subscription is on.</param>
internal sealed class WampSubscription(long Id, string Topic)
{
    /// <summary>The subscription id the client was given.</summary>
    public long Id { get; } = Id;

    /// <summary>The canonical topic the subscription is on.</summary>
    public string Topic { get; } = Topic;

    /// <summary>Completed when the <c>SUBSCRIBED</c> that announces the subscription has been sent, so no <c>EVENT</c> precedes it.</summary>
    public TaskCompletionSource Announced { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The subscription on the bus; set before any message can be delivered to it.</summary>
    public BusSubscription? Bus { get; set; }
}
