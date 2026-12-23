using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Threading.Channels;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;
using MessageBusStore = Surl.MessageBus.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// One connection's <c>v12.stomp</c> conversation (see <see cref="StompSubprotocol"/>).
/// </summary>
/// <remarks>
/// The exchange's loop calls <see cref="ReceiveMessageAsync"/> one message at a time. Messages the bus publishes arrive on the
/// publisher's thread, so they are queued and sent by one task of the session's own, each only after the answer to the
/// <c>SUBSCRIBE</c> that announces its subscription, never after the answer to the <c>UNSUBSCRIBE</c> that ends it and never
/// after the session decided the close. Leaving the bus puts what was not acknowledged back on its queues, so the end of the
/// session is over (<see cref="DisposeAsync"/>) once the session has left and the bus is saved.
/// </remarks>
internal sealed partial class StompSession : IWebSocketSubprotocolSession, IAsyncDisposable
{
    private const ushort NormalClose = 1000;
    private const ushort ProtocolErrorClose = 1002;
    private const ushort UnsupportedDataClose = 1003;
    private const ushort InternalErrorClose = 1011;
    private const ulong IdMask = (1UL << 53) - 1;

    private readonly WebSocketSubprotocolContext context;
    private readonly MessageBusStore bus;
    private readonly BusConnection busConnection;
    private readonly IIdentifierRandom random;
    private readonly long heartBeatMilliseconds;
    private readonly Lock gate = new();
    private readonly SemaphoreSlim deliveryGate = new(1, 1);
    private readonly Dictionary<string, StompSubscription> subscriptions = new(StringComparer.Ordinal);
    private readonly Channel<StreamedMessage> streamed = Channel.CreateUnbounded<StreamedMessage>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task pump;
    private readonly Dictionary<string, Func<StompFrame, Task>> bodilessCommands;
    private readonly Dictionary<long, StompOutstandingMessage> outstanding = [];
    private long lastSequence;
    private bool connected;

    // Both guarded by the gate. While an auto subscription's queue message is being sent, the session does not leave the bus:
    // leaving would put a message that is being sent back on its queue.
    private bool sendingAutoDelivery;
    private bool leaveBusAfterDelivery;
    private int disposed;

    // Completed once the session has left the bus, which an auto delivery being sent puts off.
    private readonly TaskCompletionSource leftBus = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Starts the session.
    /// </summary>
    /// <param name="context">What the connection tells the session.</param>
    /// <param name="bus">The bus whose queues a <c>/queue/</c> destination names.</param>
    /// <param name="busConnection">The session's place on the bus; disposed with the session.</param>
    /// <param name="random">The seeded source of the session id and the message ids.</param>
    /// <param name="heartBeatMilliseconds">The heart-beat interval the server offers both ways; 0 for none.</param>
    public StompSession(WebSocketSubprotocolContext context, MessageBusStore bus, BusConnection busConnection, IIdentifierRandom random, long heartBeatMilliseconds)
    {
        this.context = context;
        this.bus = bus;
        this.busConnection = busConnection;
        this.random = random;
        this.heartBeatMilliseconds = heartBeatMilliseconds;
        bodilessCommands = new Dictionary<string, Func<StompFrame, Task>>(StringComparer.Ordinal)
        {
            ["SUBSCRIBE"] = SubscribeAsync,
            ["UNSUBSCRIBE"] = UnsubscribeAsync,
            ["ACK"] = AcknowledgeAsync,
            ["NACK"] = AcknowledgeAsync,
            ["BEGIN"] = BeginAsync,
            ["COMMIT"] = CommitAsync,
            ["ABORT"] = AbortTransactionAsync,
            ["DISCONNECT"] = DisconnectAsync,
        };
        pump = IgnoringAGoneSenderAsync(PumpAsync);
    }

    /// <summary>The task that sends queued bus messages; it ends with the session or when a write fails.</summary>
    public Task Pump => pump;

    /// <inheritdoc />
    public string RedactMessage(string text) => StompRedactor.Redact(text);

    /// <inheritdoc />
    public async Task ReceiveMessageAsync(WebSocketMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Opcode != WebSocketOpcode.Text)
        {
            await FailAsync(StompErrors.Frame(StompErrors.NotText, "A v12.stomp frame is a text message", null, null), UnsupportedDataClose);

            return;
        }

        WatchIncoming();
        var reading = StompFrameReader.Read(message.Payload);
        if (reading.IsHeartBeat)
        {
            return;
        }

        var frame = reading.Frame;
        Publish(WebSocketSubprotocolPhase.ReceivedMessage, frame?.Command ?? string.Empty, frame is null ? string.Empty : IdOf(frame), RedactMessage(Encoding.UTF8.GetString(message.Payload)));
        if (frame is null)
        {
            await FailAsync(StompErrors.Frame(reading.Problem!, "The message is not a STOMP 1.2 frame", null, null), ProtocolErrorClose);

            return;
        }

        try
        {
            await AnswerAsync(frame);
        }
        catch (StompViolationException violation)
        {
            // A COMMIT refused partway has published what came before the refusal.
            await SaveBusAsync();

            // CONNECT and STOMP have no receipt ("CONNECT or STOMP Frame"), so the ERROR names none.
            var receipt = frame.Command is "CONNECT" or "STOMP" ? null : frame.Header("receipt");
            await FailAsync(StompErrors.Frame(violation.ErrorMessage, violation.Detail, receipt, violation.ExtraHeaders), ProtocolErrorClose);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        streamed.Writer.TryComplete();
        bool leaveNow;
        lock (gate)
        {
            leaveBusAfterDelivery = sendingAutoDelivery;
            leaveNow = !leaveBusAfterDelivery;
            subscriptions.Clear();
            outgoingHeartBeats?.Dispose();
            incomingWatch?.Dispose();
        }

        if (leaveNow)
        {
            LeaveBus();
        }
    }

    /// <summary>
    /// Ends the session as <see cref="Dispose"/> does, then waits until it has left the bus and saves the bus, so that the
    /// messages put back marked redelivered are in the bus's files.
    /// </summary>
    /// <returns>A task that completes once the bus is saved, or the failure to save it is noted.</returns>
    public async ValueTask DisposeAsync()
    {
        Dispose();
        await leftBus.Task;
        await SaveBusAsync();
    }

    // Leaving puts the unacknowledged messages back on their queues.
    private void LeaveBus()
    {
        busConnection.Dispose();
        leftBus.SetResult();
    }

    // The frames a client sends are SEND, SUBSCRIBE, UNSUBSCRIBE, ACK, NACK, BEGIN, COMMIT, ABORT, DISCONNECT, CONNECT and STOMP.
    private Task AnswerAsync(StompFrame frame)
    {
        if (frame.Command is "CONNECT" or "STOMP")
        {
            return connected ? throw new StompViolationException(StompErrors.AlreadyConnected, $"A second {frame.Command} arrived") : ConnectAsync(frame);
        }

        if (!connected)
        {
            throw new StompViolationException(StompErrors.NotConnected, $"{frame.Command} arrived before CONNECT");
        }

        if (frame.Command == "SEND")
        {
            return SendFrameAsync(frame);
        }

        // "Frames": only SEND, MESSAGE and ERROR may have a body.
        return frame.Body.IsEmpty ? AnswerBodilessAsync(frame) : throw new StompViolationException(StompErrors.UnexpectedBody, $"{frame.Command} carried a body");
    }

    private Task AnswerBodilessAsync(StompFrame frame) =>
        bodilessCommands.TryGetValue(frame.Command, out var answer)
            ? answer(frame)
            : throw new StompViolationException(StompErrors.UnknownCommand, $"The command {frame.Command} is not served");

    // ERROR, then the close ("ERROR": the server MUST close the connection); no more is written once the close is decided.
    private Task FailAsync(StompFrame error, ushort closeCode) => BetweenDeliveriesAsync(() => SendErrorAndCloseAsync(error, closeCode));

    private async Task SendErrorAndCloseAsync(StompFrame error, ushort closeCode)
    {
        await SendAsync(error);
        Close(closeCode, error.Header("message")!);
    }

    private void Close(ushort closeCode, string reason) => context.Sender.Close(closeCode, reason);

    private async Task BetweenDeliveriesAsync(Func<Task> action)
    {
        await deliveryGate.WaitAsync();
        try
        {
            await action();
        }
        finally
        {
            deliveryGate.Release();
        }
    }

    // Whether the connection took the whole frame; only then is it published as sent.
    private async Task<WebSocketSendOutcome> SendAsync(StompFrame frame)
    {
        var text = StompFrameWriter.Encode(frame);
        var outcome = await context.Sender.SendTextAsync(text);
        if (outcome == WebSocketSendOutcome.TakenWhole)
        {
            Publish(WebSocketSubprotocolPhase.SentMessage, frame.Command, IdOf(frame), text);
        }

        return outcome;
    }

    private void Publish(WebSocketSubprotocolPhase phase, string type, string id, string text) =>
        context.Events.Publish(new WebSocketSubprotocolEvent(
            context.ExchangeId, context.Scheme, context.Account, phase, StompSubprotocol.SubprotocolName, null, type, id, text));

    // The id an event names a frame by: the receipt it asks for or answers, else its message, else its subscription or ack id.
    private static string IdOf(StompFrame frame) =>
        frame.Header("receipt") ?? frame.Header("receipt-id") ?? frame.Header("message-id") ?? frame.Header("id") ?? string.Empty;

    // An id drawn at random from [1, 2^53], from the seeded source.
    private long NextId()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        random.NextBytes(bytes);

        return (long)((BinaryPrimitives.ReadUInt64LittleEndian(bytes) & IdMask) + 1);
    }

    private static string Show(long id) => id.ToString(CultureInfo.InvariantCulture);

    // A send that fails because the exchange ended under it has nobody to send to.
    private static async Task IgnoringAGoneSenderAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception failure) when (failure is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The exchange ended under a send (its write was cancelled, failed or was disposed).
        }
    }

    private bool IsLive(StompSubscription subscription)
    {
        lock (gate)
        {
            return subscriptions.TryGetValue(subscription.Id, out var live) && live == subscription;
        }
    }

    private async Task PumpAsync()
    {
        await foreach (var queued in streamed.Reader.ReadAllAsync())
        {
            await DeliverAsync(queued);
        }
    }

    private async Task DeliverAsync(StreamedMessage queued)
    {
        await queued.Subscription.Announced.Task;
        await BetweenDeliveriesAsync(() => IsLive(queued.Subscription) ? DeliverLiveAsync(queued) : Task.CompletedTask);
    }

    // A queue message is outstanding from before its MESSAGE is sent, so an ACK that follows at once finds it; an auto
    // subscription's is acknowledged once the connection took all of it, and its removal then written to the bus's files. One not
    // sent whole (not text, the send failed, or a close was decided first) goes back to the queue with the consumer.
    private async Task DeliverLiveAsync(StreamedMessage queued)
    {
        var frame = StompMessageFrames.ToMessageFrame(queued.Destination, Show(NextId()), queued.Subscription, queued.Message);
        if (frame is null)
        {
            await SendErrorAndCloseAsync(StompErrors.Frame(StompErrors.NotText, "A message published on a subscribed destination is not text", null, null), InternalErrorClose);

            return;
        }

        if (queued.DeliveryTag is not { } tag)
        {
            await SendAsync(frame);
        }
        else if (queued.Subscription.RequiresAcknowledgement)
        {
            MarkOutstanding(frame.Header("message-id")!, queued.Subscription, tag);
            await SendAsync(frame);
        }
        else
        {
            await SendAutoDeliveryAsync(frame, queued.Subscription, tag);
        }
    }

    // Acknowledged only once taken whole, and the removal then written; a send that fails or is dropped leaves the message unacknowledged.
    private async Task SendAutoDeliveryAsync(StompFrame frame, StompSubscription subscription, long tag)
    {
        if (!TryBeginAutoDelivery(subscription))
        {
            return;
        }

        try
        {
            if (await SendAsync(frame) != WebSocketSendOutcome.TakenWhole)
            {
                return;
            }

            _ = subscription.Queue!.Acknowledge(tag);
        }
        finally
        {
            EndAutoDelivery();
        }

        await SaveBusAsync();
    }

    // False when the session ended first.
    private bool TryBeginAutoDelivery(StompSubscription subscription)
    {
        lock (gate)
        {
            sendingAutoDelivery = IsLive(subscription);

            return sendingAutoDelivery;
        }
    }

    private void EndAutoDelivery()
    {
        bool leaveNow;
        lock (gate)
        {
            sendingAutoDelivery = false;
            leaveNow = leaveBusAfterDelivery;
        }

        if (leaveNow)
        {
            LeaveBus();
        }
    }

    private void MarkOutstanding(string messageId, StompSubscription subscription, long tag)
    {
        lock (gate)
        {
            outstanding[long.Parse(messageId, CultureInfo.InvariantCulture)] = new StompOutstandingMessage(++lastSequence, subscription, tag);
        }
    }

    private sealed record StreamedMessage(StompSubscription Subscription, BusMessage Message, long? DeliveryTag, string Destination);
}
