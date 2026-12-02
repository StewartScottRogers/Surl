using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5;

/// <summary>
/// Sends one connection's client the messages its session holds (ADR-0093 decisions 3 and 4): as
/// the sender of sections 4.3.2 and 4.3.3, first the <c>PUBLISH</c>es a resumed session still has
/// in flight, again with DUP 1, and its <c>PUBREL</c>s, in their original order
/// (<c>[MQTT-4.4.0-1]</c>); then the waiting messages in the order they arrived, never more
/// unacknowledged QoS 1 and 2 <c>PUBLISH</c>es than the client's Receive Maximum
/// (<c>[MQTT-4.9.0-1]</c>; one a control reset dropped from the session is no longer counted,
/// acknowledged by the client or not), with Packet Identifiers unique among those in flight
/// (<c>[MQTT-2.2.1-4]</c>), Topic Aliases as <see cref="Mqtt5OutboundTopicAliases"/> assigns them,
/// and the Message Expiry Interval left. A message that expired while it waited is dropped
/// (<c>[MQTT-3.3.2-5]</c>), as is one on a topic the client cannot name and one larger than the
/// client's Maximum Packet Size (<c>[MQTT-3.1.2-25]</c>).
/// </summary>
internal sealed class Mqtt5OutboundDeliveries
{
    private readonly Mqtt5Session session;
    private readonly int receiveMaximum;
    private readonly Mqtt5OutboundTopicAliases aliases;
    private readonly Func<byte[], CancellationToken, ValueTask> write;
    private readonly TopicNameLookup names;
    private readonly ExchangeContext context;
    private readonly long maxPacketBytes;

    /// <summary>
    /// Prepares to send to one connection's client.
    /// </summary>
    /// <param name="session">The client's session: what waits for it and what is in flight.</param>
    /// <param name="client">The client: its Receive Maximum, Topic Alias Maximum and Maximum Packet Size.</param>
    /// <param name="names">The bus's name lookup, which maps a canonical topic to the client's Topic Name.</param>
    /// <param name="context">The exchange's context: its scheme, clock and log.</param>
    /// <param name="write">Writes a packet's bytes to the connection, one write at a time.</param>
    public Mqtt5OutboundDeliveries(Mqtt5Session session, Mqtt5ConnectedClient client, TopicNameLookup names, ExchangeContext context, Func<byte[], CancellationToken, ValueTask> write)
    {
        receiveMaximum = client.ReceiveMaximum;
        aliases = new Mqtt5OutboundTopicAliases(client.TopicAliasMaximum);
        maxPacketBytes = client.MaximumPacketSize;
        this.session = session;
        this.names = names;
        this.context = context;
        this.write = write;
    }

    /// <summary>
    /// Resends what the session has in flight, then sends its waiting messages, in order, until
    /// <paramref name="finishToken"/> or <paramref name="cancellationToken"/> is cancelled.
    /// <paramref name="finishToken"/> only stops it taking waiting messages: every resend, and the
    /// write of a message already taken, is still completed, so nothing is left in flight unsent.
    /// <paramref name="cancellationToken"/> cuts off whatever it is doing.
    /// </summary>
    /// <param name="finishToken">Ends the sending once what is in flight has been written.</param>
    /// <param name="cancellationToken">Ends the sending at once, a write included.</param>
    /// <returns>A task that completes when the sending has ended.</returns>
    public async Task RunAsync(CancellationToken finishToken, CancellationToken cancellationToken)
    {
        using var takingNoMore = CancellationTokenSource.CreateLinkedTokenSource(finishToken, cancellationToken);
        try
        {
            await ResendInFlightAsync(cancellationToken);
            while (true)
            {
                await SendNextWaitingAsync(takingNoMore.Token, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (takingNoMore.IsCancellationRequested)
        {
        }
    }

    /// <summary>
    /// Takes the client's <c>PUBACK</c>, <c>PUBREC</c> or <c>PUBCOMP</c> for a <c>PUBLISH</c> the
    /// broker sent. One for no such <c>PUBLISH</c> is ignored, but a <c>PUBREC</c> is then answered
    /// <c>PUBREL</c> <c>0x92</c>; a <c>PUBREC</c> of <c>0x80</c> or above ends the message
    /// (<c>[MQTT-4.4.0-2]</c>), any other is answered <c>PUBREL</c>.
    /// </summary>
    /// <param name="acknowledgement">The client's packet.</param>
    /// <returns>The <c>PUBREL</c> to send, or <see langword="null"/>.</returns>
    public Mqtt5PublishResponsePacket? Acknowledge(Mqtt5PublishResponsePacket acknowledgement)
    {
        var identifier = acknowledgement.PacketIdentifier;
        lock (session.InFlightGate)
        {
            if (!session.InFlight.TryGetValue(identifier, out var publish) || publish.Awaited != acknowledgement.ResponseType)
            {
                return acknowledgement.ResponseType == Mqtt5PacketType.PublishReceived
                    ? Release(identifier, Mqtt5ReasonCode.PacketIdentifierNotFound)
                    : null;
            }

            if (publish.Awaited == Mqtt5PacketType.PublishReceived && acknowledgement.ReasonCode < Mqtt5ReasonCode.UnspecifiedError)
            {
                session.InFlight[identifier] = publish with { Awaited = Mqtt5PacketType.PublishComplete };
                return Release(identifier, Mqtt5ReasonCode.Success);
            }
        }

        session.EndFlight(identifier);
        return null;
    }

    private static Mqtt5PublishResponsePacket Release(ushort identifier, Mqtt5ReasonCode reasonCode) =>
        new(Mqtt5PacketType.PublishRelease, identifier, reasonCode, []);

    private async ValueTask ResendInFlightAsync(CancellationToken cancellationToken)
    {
        List<ushort> carried;
        lock (session.InFlightGate)
        {
            carried = [.. session.InFlight.OrderBy(entry => entry.Value.Sequence).Select(entry => entry.Key)];
        }

        foreach (var identifier in carried)
        {
            await ResendIfStillInFlightAsync(identifier, cancellationToken);
        }
    }

    // Judged as it is now, not as when the resending began: one dropped or acknowledged since is no
    // longer in flight and is not sent again, and one a PUBREC has moved on gets its PUBREL, never
    // its PUBLISH again ([MQTT-4.3.3-6]).
    private async ValueTask ResendIfStillInFlightAsync(ushort identifier, CancellationToken cancellationToken)
    {
        Mqtt5InFlightPublish? publish;
        lock (session.InFlightGate)
        {
            if (!session.InFlight.TryGetValue(identifier, out publish))
            {
                return;
            }
        }

        if (publish.Awaited == Mqtt5PacketType.PublishComplete)
        {
            await write(Mqtt5PacketEncoder.Encode(Release(identifier, Mqtt5ReasonCode.Success)), cancellationToken);
        }
        else
        {
            await ResendAsync(publish.Delivery, identifier, cancellationToken);
        }
    }

    /// <summary>
    /// Whether <see cref="SendAsync"/> would send at <paramref name="qualityOfService"/> without waiting: at QoS 0, or
    /// while fewer <c>PUBLISH</c>es are in flight than the client's Receive Maximum.
    /// </summary>
    /// <param name="qualityOfService">The delivery's QoS.</param>
    /// <returns>Whether there is room for it.</returns>
    public bool HasRoomFor(int qualityOfService) => qualityOfService == 0 || session.HasRoomInFlight(receiveMaximum);

    /// <summary>
    /// Sends one delivery now: waits for room in flight when its QoS is above 0, then writes it. Only the one-shot
    /// read calls it, after the sending loop has ended and once <see cref="HasRoomFor"/> says yes.
    /// </summary>
    /// <param name="delivery">The delivery.</param>
    /// <param name="cancellationToken">Ends the wait and the write.</param>
    /// <returns>A task that completes when it is written or dropped.</returns>
    public async ValueTask SendAsync(Mqtt5Delivery delivery, CancellationToken cancellationToken)
    {
        await WaitForRoomAsync(delivery.QualityOfService, cancellationToken);
        var now = context.TimeProvider.GetUtcNow();
        if (TopicNameToSend(delivery, now) is { } topicName)
        {
            await WriteAsync(delivery, topicName, session.PutInFlight(delivery), duplicate: false, now, cancellationToken);
        }
    }

    // The message stays in the session while it waits for room, so a connection that ends
    // meanwhile leaves it for the next one, still ahead of those that arrived after it. It leaves
    // the session and goes in flight in one step; one the session dropped before that is not sent.
    private async ValueTask SendNextWaitingAsync(CancellationToken takingNoMoreToken, CancellationToken cancellationToken)
    {
        var delivery = await session.PeekAsync(takingNoMoreToken);
        await WaitForRoomAsync(delivery.QualityOfService, takingNoMoreToken);
        var now = context.TimeProvider.GetUtcNow();
        if (TopicNameToSend(delivery, now) is not { } topicName)
        {
            session.TryTake(delivery);
        }
        else if (session.TryTakeIntoFlight(delivery, out var packetIdentifier))
        {
            await WriteAsync(delivery, topicName, packetIdentifier, duplicate: false, now, cancellationToken);
        }
    }

    // A QoS 0 PUBLISH is never in flight, so it waits for no room.
    private async ValueTask WaitForRoomAsync(int qualityOfService, CancellationToken cancellationToken)
    {
        if (qualityOfService > 0)
        {
            await session.WaitForRoomInFlightAsync(receiveMaximum, cancellationToken);
        }
    }

    private async ValueTask ResendAsync(Mqtt5Delivery delivery, ushort packetIdentifier, CancellationToken cancellationToken)
    {
        var now = context.TimeProvider.GetUtcNow();
        if (TopicNameToSend(delivery, now) is not { } topicName)
        {
            session.EndFlight(packetIdentifier);
            return;
        }

        await WriteAsync(delivery, topicName, packetIdentifier, duplicate: true, now, cancellationToken);
    }

    // The client's Topic Name for the message, or null to drop it: on a topic the client cannot
    // name, expired, or too large for the client.
    private string? TopicNameToSend(Mqtt5Delivery delivery, DateTimeOffset now)
    {
        var topic = names.FromCanonicalTopic(context.Scheme, delivery.Message.Topic);
        return topic.IsMapped && !(delivery.Message.ExpiresAt <= now) && Fits(delivery, topic.Name, now) ? topic.Name : null;
    }

    private async ValueTask WriteAsync(Mqtt5Delivery delivery, string topicName, ushort packetIdentifier, bool duplicate, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (nameOrEmpty, alias) = aliases.Assign(topicName);
        var properties = PropertiesOf(delivery, now);
        if (alias is not null)
        {
            properties.Add(alias);
        }

        await write(Mqtt5PacketEncoder.Encode(PublishOf(delivery, duplicate, nameOrEmpty, packetIdentifier, properties)), cancellationToken);
    }

    // [MQTT-3.1.2-25]: a PUBLISH larger than the client's Maximum Packet Size is dropped as if sent.
    private bool Fits(Mqtt5Delivery delivery, string topicName, DateTimeOffset now)
    {
        var size = Mqtt5PacketEncoder.Encode(PublishOf(delivery, false, topicName, 1, PropertiesOf(delivery, now))).Length;
        if (maxPacketBytes == 0 || size <= maxPacketBytes)
        {
            return true;
        }

        context.Log.Note($"A message on {topicName} is larger than the client's Maximum Packet Size; not sent.");
        return false;
    }

    // The message's own properties, then a Subscription Identifier for each subscription it is sent for.
    private static List<Mqtt5Property> PropertiesOf(Mqtt5Delivery delivery, DateTimeOffset now)
    {
        var properties = Mqtt5BusMessages.PropertiesOf(delivery.Message, now);
        properties.AddRange(delivery.SubscriptionIdentifiers.Select(identifier => Mqtt5Property.FromInteger(Mqtt5PropertyIdentifier.SubscriptionIdentifier, identifier)));
        return properties;
    }

    private static Mqtt5PublishPacket PublishOf(Mqtt5Delivery delivery, bool duplicate, string topicName, ushort packetIdentifier, IReadOnlyList<Mqtt5Property> properties) =>
        new(duplicate, delivery.QualityOfService, delivery.Retain, topicName, packetIdentifier, properties, delivery.Message.Payload.ToArray());
}
