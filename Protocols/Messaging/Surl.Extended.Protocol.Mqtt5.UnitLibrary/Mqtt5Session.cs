using System.Threading.Channels;
using Surl.MessageBus;

namespace Surl.Extended.Protocol.Mqtt5;

/// <summary>
/// One client's session (MQTT 5.0 section 4.1, ADR-0093 decision 3), which outlives a connection
/// for its Session Expiry Interval: its subscriptions on the message bus, the messages waiting to
/// go to it, the QoS 1 and 2 <c>PUBLISH</c>es sent to it and not yet acknowledged, and the QoS 2
/// Packet Identifiers it sent whose <c>PUBREL</c> has not come. <see cref="Mqtt5BrokerState"/>
/// keeps it while no connection holds it.
/// </summary>
/// <remarks>
/// The waiting messages are bounded by count and by payload bytes, connected or not; a message
/// past either bound is dropped for this session. While no connection holds the session, a
/// message that would go at QoS 0 is not queued at all (section 4.1 allows it).
/// </remarks>
internal sealed class Mqtt5Session : IDisposable
{
    /// <summary>The most messages that wait for one session at once (ADR-0093 decision 3).</summary>
    public const int MaxQueuedMessages = 1000;

    /// <summary>The most payload bytes that wait for one session at once, 16 MiB (ADR-0093 decision 3).</summary>
    public const long MaxQueuedPayloadBytes = 16 * 1024 * 1024;

    private readonly Channel<Mqtt5Delivery> queued;

    private readonly long maxQueuedPayloadBytes;
    private long queuedPayloadBytes;

    // Completed, and replaced, whenever PUBLISHes leave InFlight; guarded by InFlightGate.
    private TaskCompletionSource publishLeftFlight = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool isConnected = true;

    /// <summary>
    /// Starts a session held by the connection that opens it.
    /// </summary>
    /// <param name="clientIdentifier">The client identifier the session belongs to.</param>
    /// <param name="busConnection">The session's place on the bus, made for its client's account.</param>
    /// <param name="names">The bus's name lookup.</param>
    /// <param name="scheme">The scheme of the connection that opens it, which names the topic mapping.</param>
    /// <param name="maxQueuedMessages">The most messages that wait for it at once.</param>
    /// <param name="maxQueuedPayloadBytes">The most payload bytes that wait for it at once.</param>
    public Mqtt5Session(string clientIdentifier, BusConnection busConnection, TopicNameLookup names, string scheme, int maxQueuedMessages, long maxQueuedPayloadBytes)
    {
        ClientIdentifier = clientIdentifier;
        Scheme = scheme;
        BusConnection = busConnection;
        this.maxQueuedPayloadBytes = maxQueuedPayloadBytes;
        queued = Channel.CreateBounded<Mqtt5Delivery>(new BoundedChannelOptions(maxQueuedMessages) { FullMode = BoundedChannelFullMode.Wait, SingleReader = false });
        Subscriptions = new Mqtt5ClientSubscriptions(busConnection, names, scheme, Offer);
    }

    /// <summary>The client identifier the session belongs to.</summary>
    public string ClientIdentifier { get; }

    /// <summary>The scheme of the connection that opened the session, which names the topic mapping.</summary>
    public string Scheme { get; }

    /// <summary>The clock the session's expiry is measured on once no connection holds it; <see langword="null"/> while one does.</summary>
    public TimeProvider? Clock { get; set; }

    /// <summary>The account the session publishes and subscribes as; <see langword="null"/> for an anonymous client.</summary>
    public string? Account => BusConnection.Account;

    /// <summary>The session's place on the bus.</summary>
    public BusConnection BusConnection { get; }

    /// <summary>The session's subscriptions.</summary>
    public Mqtt5ClientSubscriptions Subscriptions { get; }

    /// <summary>The QoS 2 Packet Identifiers the client sent whose <c>PUBREL</c> has not come (method B of section 4.3.3).</summary>
    public HashSet<ushort> AwaitingRelease { get; } = [];

    /// <summary>The QoS 1 and 2 <c>PUBLISH</c>es sent to the client and not yet acknowledged, by Packet Identifier; guarded by <see cref="InFlightGate"/>.</summary>
    public Dictionary<ushort, Mqtt5InFlightPublish> InFlight { get; } = [];

    /// <summary>
    /// Guards <see cref="InFlight"/>, <see cref="LastPacketIdentifier"/>, <see cref="LastInFlightSequence"/> and the
    /// removal of a waiting message, so taking one and putting it in flight is one step to <see cref="DropDeliveries"/>.
    /// </summary>
    public Lock InFlightGate { get; } = new();

    /// <summary>The Packet Identifier given last; the next is the first above it, after 65535 wrapping to 1, not in flight.</summary>
    public ushort LastPacketIdentifier { get; set; }

    /// <summary>The sending order of the <c>PUBLISH</c> put in flight last.</summary>
    public long LastInFlightSequence { get; set; }

    /// <summary>The Session Expiry Interval in force: the <c>CONNECT</c>'s, capped, or a <c>DISCONNECT</c>'s since.</summary>
    public TimeSpan Expiry { get; set; }

    /// <summary>Whether a connection holds the session.</summary>
    public bool IsConnected
    {
        get => isConnected;
        set => isConnected = value;
    }

    /// <summary>The timer that ends the session once its expiry passes with no connection holding it.</summary>
    public ITimer? ExpiryTimer { get; set; }

    /// <summary>
    /// Queues a message for the client without waiting; a bus delivery callback calls it.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="grantedQualityOfService">The QoS the subscription granted; the message goes at the lower of it and its own.</param>
    /// <param name="retain">The RETAIN flag the delivery carries.</param>
    /// <param name="subscriptionIdentifiers">The Subscription Identifiers the delivery carries.</param>
    public void Offer(BusMessage message, int grantedQualityOfService, bool retain, IReadOnlyList<uint> subscriptionIdentifiers)
    {
        var qualityOfService = Math.Min((int)message.QualityOfService, grantedQualityOfService);
        if (!isConnected && qualityOfService == 0)
        {
            return;
        }

        var payloadBytes = message.Payload.Length;
        if (Interlocked.Add(ref queuedPayloadBytes, payloadBytes) > maxQueuedPayloadBytes
            || !queued.Writer.TryWrite(new(message, qualityOfService, retain, subscriptionIdentifiers)))
        {
            Interlocked.Add(ref queuedPayloadBytes, -payloadBytes);
        }
    }

    /// <summary>
    /// Drops every waiting message and every unacknowledged <c>PUBLISH</c> without delivering them (ADR-0159 decision 2).
    /// </summary>
    public void DropDeliveries()
    {
        lock (InFlightGate)
        {
            while (queued.Reader.TryRead(out var delivery))
            {
                Interlocked.Add(ref queuedPayloadBytes, -delivery.Message.Payload.Length);
            }

            InFlight.Clear();
            SignalPublishLeftFlight();
        }
    }

    /// <summary>
    /// Returns the next waiting message, waiting for one, and leaves it waiting: it stays in the
    /// session until <see cref="TryTake"/> takes it.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The message.</returns>
    public async ValueTask<Mqtt5Delivery> PeekAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Mqtt5Delivery? delivery;
        while (!queued.Reader.TryPeek(out delivery))
        {
            await queued.Reader.WaitToReadAsync(cancellationToken);
        }

        return delivery;
    }

    /// <summary>
    /// Takes <paramref name="delivery"/> from the waiting messages, if it is still the next of them.
    /// </summary>
    /// <param name="delivery">The message <see cref="PeekAsync"/> returned.</param>
    /// <returns>Whether it was taken; <see langword="false"/> once <see cref="DropDeliveries"/> has dropped it.</returns>
    public bool TryTake(Mqtt5Delivery delivery)
    {
        lock (InFlightGate)
        {
            if (!queued.Reader.TryPeek(out var next) || !ReferenceEquals(next, delivery))
            {
                return false;
            }

            queued.Reader.TryRead(out _);
        }

        Interlocked.Add(ref queuedPayloadBytes, -delivery.Message.Payload.Length);
        return true;
    }

    /// <summary>
    /// Takes <paramref name="delivery"/> as <see cref="TryTake"/> does and, in the same step, puts it in flight as
    /// <see cref="PutInFlight"/> does.
    /// </summary>
    /// <param name="delivery">The message <see cref="PeekAsync"/> returned.</param>
    /// <param name="packetIdentifier">The Packet Identifier to send it with; 0 at QoS 0 or when it was not taken.</param>
    /// <returns>Whether it was taken; <see langword="false"/> once <see cref="DropDeliveries"/> has dropped it.</returns>
    public bool TryTakeIntoFlight(Mqtt5Delivery delivery, out ushort packetIdentifier)
    {
        lock (InFlightGate)
        {
            var taken = TryTake(delivery);
            packetIdentifier = taken ? PutInFlight(delivery) : (ushort)0;
            return taken;
        }
    }

    /// <summary>
    /// Puts a QoS 1 or 2 <c>PUBLISH</c> of <paramref name="delivery"/> in flight under the next free Packet
    /// Identifier; a QoS 0 one is never in flight.
    /// </summary>
    /// <param name="delivery">The message about to be sent.</param>
    /// <returns>The Packet Identifier to send it with; 0 at QoS 0.</returns>
    public ushort PutInFlight(Mqtt5Delivery delivery)
    {
        if (delivery.QualityOfService == 0)
        {
            return 0;
        }

        lock (InFlightGate)
        {
            do
            {
                LastPacketIdentifier = (ushort)((LastPacketIdentifier % ushort.MaxValue) + 1);
            }
            while (InFlight.ContainsKey(LastPacketIdentifier));

            var awaited = delivery.QualityOfService == 1 ? Mqtt5PacketType.PublishAcknowledgement : Mqtt5PacketType.PublishReceived;
            InFlight[LastPacketIdentifier] = new(++LastInFlightSequence, awaited, delivery);
            return LastPacketIdentifier;
        }
    }

    /// <summary>
    /// Ends the <c>PUBLISH</c> in flight under <paramref name="packetIdentifier"/>, if there is one.
    /// </summary>
    /// <param name="packetIdentifier">Its Packet Identifier.</param>
    public void EndFlight(ushort packetIdentifier)
    {
        lock (InFlightGate)
        {
            InFlight.Remove(packetIdentifier);
            SignalPublishLeftFlight();
        }
    }

    /// <summary>
    /// Whether fewer <c>PUBLISH</c>es are in flight than <paramref name="receiveMaximum"/>.
    /// </summary>
    /// <param name="receiveMaximum">The connected client's Receive Maximum.</param>
    /// <returns>Whether one more may be sent (<c>[MQTT-4.9.0-1]</c>).</returns>
    public bool HasRoomInFlight(int receiveMaximum) => PublishLeavingFlightIfFull(receiveMaximum) is null;

    /// <summary>
    /// Waits until fewer <c>PUBLISH</c>es are in flight than <paramref name="receiveMaximum"/>: until one is
    /// acknowledged, ended or dropped. Room is not reserved, so only one sender at a time may rely on it.
    /// </summary>
    /// <param name="receiveMaximum">The connected client's Receive Maximum.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>A task that completes when there is room.</returns>
    public async ValueTask WaitForRoomInFlightAsync(int receiveMaximum, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (PublishLeavingFlightIfFull(receiveMaximum) is { } leaving)
        {
            await leaving.WaitAsync(cancellationToken);
        }
    }

    // Null while there is room; otherwise a task that completes when a PUBLISH next leaves flight.
    private Task? PublishLeavingFlightIfFull(int receiveMaximum)
    {
        lock (InFlightGate)
        {
            return InFlight.Count < receiveMaximum ? null : publishLeftFlight.Task;
        }
    }

    // Under InFlightGate.
    private void SignalPublishLeftFlight()
    {
        publishLeftFlight.SetResult();
        publishLeftFlight = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>
    /// Ends the session: its expiry timer and its subscriptions.
    /// </summary>
    public void Dispose()
    {
        ExpiryTimer?.Dispose();
        BusConnection.Dispose();
    }
}
