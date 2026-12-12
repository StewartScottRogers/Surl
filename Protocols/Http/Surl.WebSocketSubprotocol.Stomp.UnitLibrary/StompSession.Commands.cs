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

    private readonly Dictionary<string, List<HeldSend>> transactions = new(StringComparer.Ordinal);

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
        var requiresAcknowledgement = RequiresAcknowledgement(frame.Header("ack"));
        var filter = TopicOf(StompDestinationNames.ToSubscribeDestination(destination));
        if (subscriptions.ContainsKey(id))
        {
            throw new StompViolationException(StompErrors.DuplicateSubscriptionId, "A SUBSCRIBE reused the id of a live subscription");
        }

        var subscription = new StompSubscription(id, requiresAcknowledgement);
        BusSubscribeResult result;
        lock (gate)
        {
            result = busConnection.Subscribe(filter, message => streamed.Writer.TryWrite(new StreamedMessage(subscription, message)));
            if (result.Subscription is { } busSubscription)
            {
                subscription.Bus = busSubscription;
                subscriptions.Add(id, subscription);
            }
        }

        if (result.Subscription is null)
        {
            throw Refusal(result.Outcome);
        }

        try
        {
            await ReceiptAsync(frame);
        }
        finally
        {
            subscription.Announced.TrySetResult();
        }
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
            }

            removed?.Bus!.Dispose();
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
        var topic = TopicOf(StompDestinationNames.ToPublishDestination(destination));
        if (frame.Header("transaction") is { } transaction)
        {
            HeldIn(transaction).Add(new HeldSend(topic, frame));
        }
        else
        {
            PublishToBus(topic, frame);
        }

        await ReceiptAsync(frame);
    }

    // Topic subscriptions have nothing to settle or redeliver, so an ACK or NACK of a message takes no effect beyond its receipt.
    private async Task AcknowledgeAsync(StompFrame frame)
    {
        _ = Required(frame, "id", StompErrors.MissingIdHeader);
        if (frame.Header("transaction") is { } transaction)
        {
            _ = HeldIn(transaction);
        }

        await ReceiptAsync(frame);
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
            PublishToBus(held.Topic, held.Frame);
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
        context.Sender.Close(NormalClose, "DISCONNECT");
    }

    private async Task ReceiptAsync(StompFrame frame)
    {
        if (frame.Header("receipt") is { } receipt)
        {
            await SendAsync(new StompFrame("RECEIPT", new KeyValuePair<string, string>("receipt-id", receipt)));
        }
    }

    private void PublishToBus(string topic, StompFrame send)
    {
        var result = busConnection.Publish(StompMessageFrames.ToBusMessage(topic, send));
        if (result.Outcome != MessageBusOutcome.Succeeded)
        {
            throw Refusal(result.Outcome);
        }
    }

    private List<HeldSend> TakeTransaction(StompFrame frame) =>
        transactions.Remove(Required(frame, "transaction", StompErrors.MissingTransactionHeader), out var held)
            ? held
            : throw new StompViolationException(StompErrors.UnknownTransaction, $"{frame.Command} named no open transaction");

    private List<HeldSend> HeldIn(string transaction) =>
        transactions.TryGetValue(transaction, out var held)
            ? held
            : throw new StompViolationException(StompErrors.UnknownTransaction, "A frame named no open transaction");

    private static string Required(StompFrame frame, string name, string error) =>
        frame.Header(name) ?? throw new StompViolationException(error, $"{frame.Command} carried no {name} header");

    // "SUBSCRIBE": the ack header is auto (the default), client or client-individual.
    private static bool RequiresAcknowledgement(string? ack) => ack switch
    {
        null or "auto" => false,
        "client" or "client-individual" => true,
        _ => throw new StompViolationException(StompErrors.InvalidAckMode, "A SUBSCRIBE named an ack mode STOMP does not have"),
    };

    // /topic/<t> is the canonical topic <t> the stomp:// server and MQTT see; a /queue/ destination is not served here.
    private static string TopicOf(BusDestinationMapping mapping)
    {
        if (!mapping.IsMapped)
        {
            throw new StompViolationException(StompErrors.UnknownDestination, "The destination is neither /topic/<name> nor /queue/<name>");
        }

        return mapping.Destination!.Kind == BusDestinationKind.Topic
            ? mapping.Destination.Name
            : throw new StompViolationException(StompErrors.QueueNotServed, "Only /topic/ destinations are served over v12.stomp");
    }

    private static StompViolationException Refusal(MessageBusOutcome outcome) => new(
        outcome switch
        {
            MessageBusOutcome.AccessDenied => StompErrors.AccessRefused,
            MessageBusOutcome.TooManySubscriptions => StompErrors.TooManySubscriptions,
            _ => StompErrors.ResourceLimitExceeded,
        },
        $"The bus refused the frame ({outcome})");

    private sealed record HeldSend(string Topic, StompFrame Frame);
}
