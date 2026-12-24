using System.Globalization;
using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// The frames a client sends (STOMP 1.2, "Client Frames"): each one that takes effect is answered <c>RECEIPT</c> when it carries a
/// <c>receipt</c> header, and each one that cannot is a <see cref="StompViolationException"/>.
/// </summary>
internal sealed partial class StompSession
{
    /// <summary>The most transactions one session may hold open.</summary>
    public const int MaxOpenTransactions = 32;

    private const string QueueAccessPrefix = "$queue/";

    private static readonly BusQueueFlags DeclaredQueueFlags = new(Durable: true);

    private readonly Dictionary<string, List<HeldFrame>> transactions = new(StringComparer.Ordinal);

    // "CONNECT or STOMP Frame": the client must offer 1.2; its login and passcode are not checked, because the upgrade's login
    // decided who is on the connection (ADR-0225 decision 4).
    private async Task ConnectAsync(StompFrame frame)
    {
        var acceptVersion = frame.Header("accept-version") ?? "1.0";
        if (!acceptVersion.Split(',').Contains("1.2"))
        {
            throw new StompViolationException(StompErrors.UnsupportedProtocolVersion, "This subprotocol speaks only STOMP 1.2", [new("version", "1.2")]);
        }

        if (!StompHeartBeat.TryParse(frame.Header("heart-beat"), out var client))
        {
            throw new StompViolationException(StompErrors.InvalidHeartBeat, "The heart-beat header was not two non-negative integers");
        }

        connected = true;
        var server = new StompHeartBeat(heartBeatMilliseconds, heartBeatMilliseconds);
        await SendAsync(new StompFrame(
            "CONNECTED",
            new KeyValuePair<string, string>("version", "1.2"),
            new KeyValuePair<string, string>("heart-beat", server.ToString()),
            new KeyValuePair<string, string>("session", Show(NextId())),
            new KeyValuePair<string, string>("server", "Surl")));
        StartHeartBeats(client, server);
    }

    private async Task SubscribeAsync(StompFrame frame)
    {
        var destination = Required(frame, "destination", StompErrors.MissingDestinationHeader);
        var id = Required(frame, "id", StompErrors.MissingIdHeader);
        var ackMode = AckModeOf(frame.Header("ack"));
        var bound = DestinationOf(StompDestinationNames.ToSubscribeDestination(destination));
        if (subscriptions.ContainsKey(id))
        {
            throw new StompViolationException(StompErrors.DuplicateSubscriptionId, "A SUBSCRIBE reused the id of a live subscription");
        }

        var subscription = new StompSubscription(id, ackMode);
        var outcome = bound.Kind == BusDestinationKind.Topic ? SubscribeToTopic(subscription, bound.Name) : SubscribeToQueue(subscription, bound.Name);
        if (outcome != MessageBusOutcome.Succeeded)
        {
            throw Refusal(outcome);
        }

        try
        {
            await ReceiptAsync(frame);
        }
        finally
        {
            subscription.Announced.TrySetResult();

            // A queue's messages follow the answer to the SUBSCRIBE.
            subscription.Queue?.Start();
        }
    }

    private MessageBusOutcome SubscribeToTopic(StompSubscription subscription, string filter)
    {
        lock (gate)
        {
            var result = busConnection.Subscribe(filter, message => streamed.Writer.TryWrite(
                new StreamedMessage(subscription, message, null, StompDestinationNames.ToDestination(new BusDestination(BusDestinationKind.Topic, message.Topic)))));
            if (result.Subscription is { } busSubscription)
            {
                subscription.Topic = busSubscription;
                subscriptions.Add(subscription.Id, subscription);
            }

            return result.Outcome;
        }
    }

    private MessageBusOutcome SubscribeToQueue(StompSubscription subscription, string queue)
    {
        var declared = DeclareQueue(queue, TopicAccessRights.Subscribe);
        if (declared != MessageBusOutcome.Succeeded)
        {
            return declared;
        }

        lock (gate)
        {
            var result = busConnection.Consume(queue, delivery => streamed.Writer.TryWrite(
                new StreamedMessage(subscription, delivery.Message, delivery.DeliveryTag, StompDestinationNames.ToDestination(new BusDestination(BusDestinationKind.Queue, delivery.QueueName)))));
            if (result.Consumer is { } consumer)
            {
                subscription.Queue = consumer;
                subscriptions.Add(subscription.Id, subscription);
            }

            return result.Outcome;
        }
    }

    // As the stomp:// server does: access to $queue/<q> is judged before the queue is made, so a refused caller creates nothing.
    private MessageBusOutcome DeclareQueue(string queue, TopicAccessRights right)
    {
        if (!bus.GetTopicAccess(context.Account, QueueAccessPrefix + queue).HasFlag(right))
        {
            return MessageBusOutcome.AccessDenied;
        }

        return busConnection.DeclareQueue(queue, DeclaredQueueFlags).Outcome is MessageBusOutcome.TooManyQueues
            ? MessageBusOutcome.TooManyQueues
            : MessageBusOutcome.Succeeded;
    }

    // An unknown id is ignored, as the stomp:// server ignores it; once the RECEIPT is out no MESSAGE follows for the subscription.
    private async Task UnsubscribeAsync(StompFrame frame)
    {
        var id = Required(frame, "id", StompErrors.MissingIdHeader);
        await deliveryGate.WaitAsync();
        try
        {
            StompSubscription? removed;
            lock (gate)
            {
                subscriptions.Remove(id, out removed);
                foreach (var message in outstanding.Where(pair => pair.Value.Subscription == removed).ToList())
                {
                    outstanding.Remove(message.Key);
                }
            }

            removed?.End();
            await ReceiptAsync(frame);
        }
        finally
        {
            deliveryGate.Release();
        }
    }

    private async Task SendFrameAsync(StompFrame frame)
    {
        var destination = Required(frame, "destination", StompErrors.MissingDestinationHeader);
        var target = DestinationOf(StompDestinationNames.ToPublishDestination(destination));
        if (frame.Header("transaction") is { } transaction)
        {
            HeldIn(transaction).Add(new HeldFrame(frame, target));
        }
        else
        {
            PublishToBus(target, frame);
        }

        await ReceiptAsync(frame);
    }

    // "ACK", "NACK": the id is the ack header of the MESSAGE. Topic messages are never outstanding, so an ACK or NACK of one, or of
    // an unknown or settled message, takes no effect beyond its receipt; a queue message is acknowledged or put back (NACK requeues).
    private async Task AcknowledgeAsync(StompFrame frame)
    {
        _ = Required(frame, "id", StompErrors.MissingIdHeader);
        if (frame.Header("transaction") is { } transaction)
        {
            HeldIn(transaction).Add(new HeldFrame(frame, null));
        }
        else
        {
            Settle(frame);
        }

        await ReceiptAsync(frame);
    }

    // "client" mode settles the named message and every earlier one of its subscription, "client-individual" the named one.
    private void Settle(StompFrame frame)
    {
        foreach (var message in TakeSettled(frame.Header("id")!))
        {
            _ = frame.Command == "ACK"
                ? message.Subscription.Queue!.Acknowledge(message.DeliveryTag)
                : message.Subscription.Queue!.Reject(message.DeliveryTag, requeue: true);
        }
    }

    private List<StompOutstandingMessage> TakeSettled(string idText)
    {
        lock (gate)
        {
            if (!long.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out var messageId)
                || !outstanding.TryGetValue(messageId, out var named))
            {
                return [];
            }

            var settled = named.Subscription.AckMode == StompAckMode.Client
                ? outstanding.Values.Where(message => message.Subscription == named.Subscription && message.Sequence <= named.Sequence).OrderBy(message => message.Sequence).ToList()
                : [named];
            foreach (var message in settled)
            {
                outstanding.Remove(outstanding.First(pair => pair.Value == message).Key);
            }

            return settled;
        }
    }

    private async Task BeginAsync(StompFrame frame)
    {
        var name = Required(frame, "transaction", StompErrors.MissingTransactionHeader);
        if (transactions.ContainsKey(name))
        {
            throw new StompViolationException(StompErrors.DuplicateTransaction, "BEGIN named a transaction already open");
        }

        if (transactions.Count >= MaxOpenTransactions)
        {
            throw new StompViolationException(StompErrors.ResourceLimitExceeded, $"BEGIN would open more than {MaxOpenTransactions} transactions");
        }

        transactions.Add(name, []);
        await ReceiptAsync(frame);
    }

    // Each held frame takes effect in order, as if sent then.
    private async Task CommitAsync(StompFrame frame)
    {
        foreach (var held in TakeTransaction(frame))
        {
            if (held.Target is { } target)
            {
                PublishToBus(target, held.Frame);
            }
            else
            {
                Settle(held.Frame);
            }
        }

        await ReceiptAsync(frame);
    }

    private async Task AbortTransactionAsync(StompFrame frame)
    {
        _ = TakeTransaction(frame);
        await ReceiptAsync(frame);
    }

    // "DISCONNECT": the RECEIPT first, then the connection ends.
    private async Task DisconnectAsync(StompFrame frame)
    {
        await ReceiptAsync(frame);
        await BetweenDeliveriesAsync(() =>
        {
            Close(NormalClose, "DISCONNECT");

            return Task.CompletedTask;
        });
    }

    // What the frame changed on the bus is written before its RECEIPT.
    private async Task ReceiptAsync(StompFrame frame)
    {
        await SaveBusAsync();
        if (frame.Header("receipt") is { } receipt)
        {
            await SendAsync(new StompFrame("RECEIPT", new KeyValuePair<string, string>("receipt-id", receipt)));
        }
    }

    // ADR-0100 decision 3.7: a failed write is noted; the change stays in memory and serving goes on.
    private async Task SaveBusAsync()
    {
        // Never cancelled: a message received or delivered as the server stops is written all the same.
        var saved = await bus.SaveChangesAsync(CancellationToken.None);
        if (saved.Outcome != MessageBusOutcome.Succeeded)
        {
            context.Log.Note($"The message bus could not save its files ({saved.FailureMessage}); the change is kept in memory.");
        }
    }

    private void PublishToBus(BusDestination target, StompFrame send)
    {
        var message = StompMessageFrames.ToBusMessage(target.Name, send);
        var outcome = target.Kind == BusDestinationKind.Topic ? busConnection.Publish(message).Outcome : SendToQueue(target.Name, message);
        if (outcome != MessageBusOutcome.Succeeded)
        {
            throw Refusal(outcome);
        }
    }

    private MessageBusOutcome SendToQueue(string queue, BusMessage message)
    {
        var declared = DeclareQueue(queue, TopicAccessRights.Publish);

        return declared == MessageBusOutcome.Succeeded ? bus.PublishToQueue(queue, message, context.Account, busConnection.Exchange) : declared;
    }

    private List<HeldFrame> TakeTransaction(StompFrame frame) =>
        transactions.Remove(Required(frame, "transaction", StompErrors.MissingTransactionHeader), out var held)
            ? held
            : throw new StompViolationException(StompErrors.UnknownTransaction, $"{frame.Command} named no open transaction");

    private List<HeldFrame> HeldIn(string transaction) =>
        transactions.TryGetValue(transaction, out var held)
            ? held
            : throw new StompViolationException(StompErrors.UnknownTransaction, "A frame named no open transaction");

    private static string Required(StompFrame frame, string name, string error) =>
        frame.Header(name) ?? throw new StompViolationException(error, $"{frame.Command} carried no {name} header");

    // "SUBSCRIBE": the ack header is auto (the default), client or client-individual.
    private static StompAckMode AckModeOf(string? ack) => ack switch
    {
        null or "auto" => StompAckMode.Auto,
        "client" => StompAckMode.Client,
        "client-individual" => StompAckMode.ClientIndividual,
        _ => throw new StompViolationException(StompErrors.InvalidAckMode, "A SUBSCRIBE named an ack mode STOMP does not have"),
    };

    // /topic/<t> is the canonical topic <t> the stomp:// server and MQTT see; /queue/<q> is the bus queue <q> it and AMQP see.
    private static BusDestination DestinationOf(BusDestinationMapping mapping) =>
        mapping.IsMapped
            ? mapping.Destination!
            : throw new StompViolationException(StompErrors.UnknownDestination, "The destination is neither /topic/<name> nor /queue/<name>");

    private static StompViolationException Refusal(MessageBusOutcome outcome) => new(
        outcome switch
        {
            MessageBusOutcome.AccessDenied => StompErrors.AccessRefused,
            MessageBusOutcome.TooManySubscriptions => StompErrors.TooManySubscriptions,
            _ => StompErrors.ResourceLimitExceeded,
        },
        $"The bus refused the frame ({outcome})");

    // A SEND (its target) or an ACK or NACK (no target) held until COMMIT.
    private sealed record HeldFrame(StompFrame Frame, BusDestination? Target);
}
