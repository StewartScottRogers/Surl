using Surl.MessageBus;

namespace Surl.Extended.Protocol.Amqp0;

/// <summary>
/// The basic class's delivering side: <c>qos</c>, <c>consume</c>, <c>cancel</c>, <c>get</c>,
/// <c>ack</c>, <c>reject</c>, <c>nack</c> and <c>recover</c>, and the deliveries themselves
/// (ADR-0112 decision 6).
/// </summary>
internal sealed partial class Amqp0BrokerConnection
{
    /// <summary>The most deliveries a consumer holds unsettled when <c>prefetch-count</c> is 0 or larger: 1000 (decision 8).</summary>
    internal const int ConsumerWindow = 1000;

    private static readonly Amqp0MethodPayload QosOk = new(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.QosOk, ReadOnlyMemory<byte>.Empty);
    private static readonly Amqp0MethodPayload RecoverOk = new(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.RecoverOk, ReadOnlyMemory<byte>.Empty);
    private static readonly Amqp0MethodPayload GetEmpty = new(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.GetEmpty, new byte[1]);

    private void Consume(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        arguments.ReadShort();
        var queue = ResolveQueue(channel, arguments.ReadShortString());
        var tag = arguments.ReadShortString();
        var bits = arguments.ReadBits(4);
        arguments.ReadFieldTable();
        tag = tag.Length == 0 ? GenerateName("amq.ctag-") : tag;
        if (channel.Consumers.ContainsKey(tag))
        {
            throw new Amqp0ConnectionException(Amqp0ReplyCode.NotAllowed, "NOT_ALLOWED - consumer tag in use");
        }

        var consumer = new Amqp0Consumer(tag, noAck: bits[1]);
        var window = consumer.NoAck ? 0 : WindowOf(channel);
        var consumed = Bus.Consume(queue, delivery => Deliver(channel, consumer, delivery), window, exclusive: bits[2]);
        Refuse(consumed.Outcome);
        consumer.Bus = consumed.Consumer!;
        consumer.Registration = new(queue, this, () => EndConsumerOfDeletedQueue(channel, consumer));
        lock (channel.Gate)
        {
            channel.Consumers.Add(tag, consumer);
        }

        consumers.Add(consumer.Registration);
        if (!bits[3])
        {
            SendMethod(channel.Number, TaggedMethod(Amqp0BasicMethodId.ConsumeOk, tag));
        }

        consumer.Bus.Start();
    }

    // The bus consumer takes no more than the channel's window could ever let out at once.
    private int WindowOf(Amqp0Channel channel)
    {
        lock (windowGate)
        {
            var prefetchCount = channel.Window.PrefetchCount;
            return prefetchCount is 0 or > ConsumerWindow ? ConsumerWindow : prefetchCount;
        }
    }

    private static Amqp0MethodPayload TaggedMethod(ushort methodId, string tag) =>
        MethodOf(Amqp0BasicMethodId.ClassId, methodId, writer => writer.WriteShortString(tag));

    // The consumer's deliveries end; those outstanding stay so until settled or the channel closes.
    private void CancelConsumer(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        var tag = arguments.ReadShortString();
        var noWait = arguments.ReadBits(1)[0];
        if (TakeConsumer(channel, tag) is { } consumer)
        {
            consumers.Remove(consumer.Registration);
            consumer.Bus.Stop();
            channel.Stopped.Add(consumer);
            RequeueWaitingDeliveries(consumer);
        }

        if (!noWait)
        {
            SendMethod(channel.Number, TaggedMethod(Amqp0BasicMethodId.CancelOk, tag));
        }
    }

    // Another connection's thread may end a consumer too (a deleted queue), so the channel's gate guards its consumers.
    private static Amqp0Consumer? TakeConsumer(Amqp0Channel channel, string tag)
    {
        lock (channel.Gate)
        {
            return channel.Consumers.Remove(tag, out var consumer) ? consumer : null;
        }
    }

    // The bus already ended the consumer with its queue. A client that announced consumer_cancel_notify
    // is told with basic.cancel (60.30), no-wait set; any other just stops receiving.
    internal void EndConsumerOfDeletedQueue(Amqp0Channel channel, Amqp0Consumer consumer)
    {
        if (TakeConsumer(channel, consumer.Tag) is null)
        {
            return;
        }

        consumer.Bus.Dispose();
        if (clientAcceptsConsumerCancel)
        {
            SendMethod(channel.Number, MethodOf(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.Cancel, writer =>
            {
                writer.WriteShortString(consumer.Tag);
                writer.WriteBits([true]);
            }));
        }
    }

    // Called on the bus's thread: never blocks, only queues the delivery for writing. A consumer that
    // acknowledges is held to the basic.qos windows; a no-ack one is not (the qos fields' text).
    internal void Deliver(Amqp0Channel channel, Amqp0Consumer consumer, BusQueueDelivery delivery)
    {
        if (!consumer.NoAck)
        {
            DeliverWithinWindows(new(channel, consumer, delivery));
            return;
        }

        WriteDelivery(channel, consumer, delivery, windowed: null, () => RemoveWrittenAsync(() => consumer.Bus.Acknowledge(delivery.DeliveryTag)));
    }

    // ADR-0112 decision 6: a no-ack delivery leaves its queue once the connection has taken it, not
    // before, so one the client never got stays; the removal is then written to the bus's files.
    private async ValueTask RemoveWrittenAsync(Func<MessageBusOutcome> acknowledge)
    {
        acknowledge();
        await SaveBusAsync();
    }

    // Under the channel's gate: a new delivery tag, outstanding unless the consumer is no-ack, and the bytes sent or held by channel.flow.
    private void WriteDelivery(
        Amqp0Channel channel, Amqp0Consumer consumer, BusQueueDelivery delivery, Amqp0WindowedDelivery? windowed, Func<ValueTask>? written = null)
    {
        var content = Amqp0BusMessages.ToOutgoingContent(delivery.Message, delivery.QueueName, context.TimeProvider.GetUtcNow(), topicNames);
        lock (channel.Gate)
        {
            // A delivery the bus took before the channel ended a no-ack consumer may still arrive: it
            // is not sent, and goes back with the consumer.
            if (consumer.HasEnded)
            {
                return;
            }

            var tag = NextDeliveryTag(channel, windowed is null ? null : new(consumer.Bus, delivery.QueueName, delivery.DeliveryTag, windowed));
            var method = MethodOf(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.Deliver, writer =>
            {
                writer.WriteShortString(consumer.Tag);
                writer.WriteLongLong(tag);
                writer.WriteBits([delivery.Redelivered]);
                writer.WriteShortString(content.Exchange);
                writer.WriteShortString(content.RoutingKey);
            });
            var write = new Amqp0OutgoingWrite(EncodeContent(channel.Number, method, content), written);
            if (channel.FlowActive)
            {
                Send(write);
            }
            else
            {
                channel.Held.Add(write);
            }
        }
    }

    // Delivery tags run from 1 per channel, consumer deliveries and get-ok together. Call under the gate.
    private static ulong NextDeliveryTag(Amqp0Channel channel, Amqp0OutstandingDelivery? outstanding)
    {
        var tag = ++channel.LastDeliveryTag;
        if (outstanding is not null)
        {
            channel.Outstanding.Add(tag, outstanding);
        }

        return tag;
    }

    private void Get(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        arguments.ReadShort();
        var queue = ResolveQueue(channel, arguments.ReadShortString());
        var noAck = arguments.ReadBits(1)[0];
        var got = Bus.GetFromQueue(queue);
        Refuse(got.Outcome);
        if (got.Delivery is not { } delivery)
        {
            SendMethod(channel.Number, GetEmpty);
            return;
        }

        var content = Amqp0BusMessages.ToOutgoingContent(delivery.Message, queue, context.TimeProvider.GetUtcNow(), topicNames);
        lock (channel.Gate)
        {
            var tag = NextDeliveryTag(channel, noAck ? null : new(null, queue, delivery.DeliveryTag));
            var method = MethodOf(Amqp0BasicMethodId.ClassId, Amqp0BasicMethodId.GetOk, writer =>
            {
                writer.WriteLongLong(tag);
                writer.WriteBits([delivery.Redelivered]);
                writer.WriteShortString(content.Exchange);
                writer.WriteShortString(content.RoutingKey);
                writer.WriteLong((uint)got.ReadyMessageCount);
            });
            Func<ValueTask>? written = noAck
                ? () => RemoveWrittenAsync(() => Bus.AcknowledgeGet(queue, delivery.DeliveryTag))
                : null;
            Send(new Amqp0OutgoingWrite(EncodeContent(channel.Number, method, content), written));
        }
    }

    private void Acknowledge(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        var tag = arguments.ReadLongLong();
        var multiple = arguments.ReadBits(1)[0];
        SettleOrBuffer(channel, TakeOutstandingOrRefuse(channel, tag, multiple), acknowledge: true, requeue: false);
    }

    private void Reject(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        var tag = arguments.ReadLongLong();
        var requeue = arguments.ReadBits(1)[0];
        SettleOrBuffer(channel, TakeOutstandingOrRefuse(channel, tag, multiple: false), acknowledge: false, requeue);
    }

    private void Nack(Amqp0Channel channel, Amqp0WireReader arguments)
    {
        var tag = arguments.ReadLongLong();
        var bits = arguments.ReadBits(2);
        SettleOrBuffer(channel, TakeOutstandingOrRefuse(channel, tag, multiple: bits[0]), acknowledge: false, requeue: bits[1]);
    }

    // With requeue every outstanding delivery of the channel goes back to its queue, marked
    // redelivered; without it each is written again to the consumer that had it.
    private void Recover(Amqp0Channel channel, Amqp0WireReader arguments, bool answer)
    {
        var requeue = arguments.ReadBits(1)[0];
        var taken = TakeOutstanding(channel, 0, multiple: true).Values;
        if (requeue)
        {
            Settle(taken, acknowledge: false, requeue: true);
        }
        else
        {
            RedeliverToOriginalConsumers(channel, taken);
        }

        if (answer)
        {
            SendMethod(channel.Number, RecoverOk);
        }
    }

    // Rule ack/exists: a tag not outstanding on this channel is 406; tag 0 with multiple is every one.
    private static SortedDictionary<ulong, Amqp0OutstandingDelivery> TakeOutstandingOrRefuse(Amqp0Channel channel, ulong tag, bool multiple)
    {
        lock (channel.Gate)
        {
            if (!(multiple && tag == 0) && !channel.Outstanding.ContainsKey(tag))
            {
                throw new Amqp0ChannelException(Amqp0ReplyCode.PreconditionFailed, "PRECONDITION_FAILED - unknown delivery tag");
            }

            return TakeOutstanding(channel, tag, multiple);
        }
    }

    // Removes the deliveries up to tag with multiple (all of them for tag 0), else the one tag.
    private static SortedDictionary<ulong, Amqp0OutstandingDelivery> TakeOutstanding(Amqp0Channel channel, ulong tag, bool multiple)
    {
        lock (channel.Gate)
        {
            var tags = multiple
                ? channel.Outstanding.Keys.Where(outstanding => tag == 0 || outstanding <= tag).ToList()
                : [tag];
            var taken = new SortedDictionary<ulong, Amqp0OutstandingDelivery>();
            foreach (var outstanding in tags)
            {
                taken.Add(outstanding, channel.Outstanding[outstanding]);
                channel.Outstanding.Remove(outstanding);
            }

            return taken;
        }
    }

    // A tag is refused at once on a transacted channel too (rule ack/exists); its settlement waits for commit.
    private void SettleOrBuffer(Amqp0Channel channel, SortedDictionary<ulong, Amqp0OutstandingDelivery> taken, bool acknowledge, bool requeue)
    {
        if (channel.Transaction is { } transaction)
        {
            transaction.AddSettlement(taken, acknowledge, requeue);
        }
        else
        {
            Settle(taken.Values, acknowledge, requeue);
        }
    }

    // Settled outside the channel's gate: the bus may deliver again at once, on this thread.
    private void Settle(IEnumerable<Amqp0OutstandingDelivery> deliveries, bool acknowledge, bool requeue)
    {
        var settled = deliveries.ToList();
        LeaveWindows(settled);
        foreach (var delivery in settled)
        {
            _ = (delivery.Consumer, acknowledge) switch
            {
                (null, true) => Bus.AcknowledgeGet(delivery.QueueName, delivery.BusDeliveryTag),
                (null, false) => Bus.RejectGet(delivery.QueueName, delivery.BusDeliveryTag, requeue),
                (_, true) => delivery.Consumer!.Acknowledge(delivery.BusDeliveryTag),
                _ => delivery.Consumer!.Reject(delivery.BusDeliveryTag, requeue),
            };
        }
    }

    // The method frame, the content header and the body in frames of at most frame-max less 8 bytes, as one write.
    private byte[] EncodeContent(ushort channel, Amqp0MethodPayload method, Amqp0OutgoingContent content)
    {
        var frames = new List<byte[]>
        {
            Amqp0Frame.ForMethod(channel, method).Encode(),
            Amqp0Frame.ForContentHeader(channel, new(Amqp0BasicMethodId.ClassId, (ulong)content.Body.Length, content.PropertyFlags, content.PropertyList)).Encode(),
        };
        var largestBody = frameMax - Amqp0Frame.OverheadBytes;
        for (var offset = 0; offset < content.Body.Length; offset += largestBody)
        {
            var body = content.Body.Slice(offset, Math.Min(largestBody, content.Body.Length - offset));
            frames.Add(new Amqp0Frame(Amqp0FrameType.ContentBody, channel, body).Encode());
        }

        return [.. frames.SelectMany(frame => frame)];
    }
}
