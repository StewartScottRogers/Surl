using Surl.Protocol.Abstractions;

namespace Surl.MessageBus;

/// <summary>
/// The bus's named queues (ADR-0100, decision 3.3): FIFOs of messages with competing
/// consumers, each delivery unacknowledged until acknowledged, and put back at its place,
/// marked redelivered, by a reject with requeue, a recover, or its consumer's end. A consumer
/// with a delivery credit (ADR-0146, Amendment 7) holds its deliveries until it claims them,
/// and one that goes back unclaimed keeps the mark it had before.
/// </summary>
public sealed partial class MessageBus
{
    private readonly Dictionary<string, NamedQueue> queues = new(StringComparer.Ordinal);
    private long queuedBytes;

    /// <summary>
    /// Puts <paramref name="message"/> straight into one named queue, as AMQP 0-9-1's default
    /// exchange and a STOMP <c>SEND</c> to <c>/queue/&lt;q&gt;</c> do. Its topic is not checked:
    /// a queue message is delivered by its queue's name. A message already expired is dropped.
    /// Any connection may send to an exclusive queue, but none to a queue carrying a subscription
    /// description (ADR-0146, Amendment 6). It is sent for an anonymous caller:
    /// <see cref="PublishToQueue(string, BusMessage, string?)"/> with no account.
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message. The bus keeps its own copy of every byte.</param>
    /// <returns><see cref="MessageBusOutcome.Succeeded"/>, <see cref="MessageBusOutcome.MessageTooLarge"/>,
    /// <see cref="MessageBusOutcome.AccessDenied"/>, <see cref="MessageBusOutcome.UnknownQueue"/>
    /// (also for a queue carrying a subscription description, which takes no direct send)
    /// or <see cref="MessageBusOutcome.QueueFull"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public MessageBusOutcome PublishToQueue(string queueName, BusMessage message) =>
        PublishToQueue(queueName, message, account: null);

    /// <summary>
    /// Puts <paramref name="message"/> straight into one named queue as
    /// <see cref="PublishToQueue(string, BusMessage)"/> says, for <paramref name="account"/>:
    /// refused with <see cref="MessageBusOutcome.AccessDenied"/>, whether or not the queue
    /// exists, when the configured grants give it no <c>pub</c> on <c>$queue/&lt;name&gt;</c>
    /// (ADR-0102, decision 3.4).
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message. The bus keeps its own copy of every byte.</param>
    /// <param name="account">The sender's account, or <see langword="null"/> for an anonymous one.</param>
    /// <returns><see cref="MessageBusOutcome.Succeeded"/>, <see cref="MessageBusOutcome.MessageTooLarge"/>,
    /// <see cref="MessageBusOutcome.AccessDenied"/>, <see cref="MessageBusOutcome.UnknownQueue"/>
    /// (also for a queue carrying a subscription description, which takes no direct send)
    /// or <see cref="MessageBusOutcome.QueueFull"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queueName"/> or
    /// <paramref name="message"/> is <see langword="null"/>.</exception>
    public MessageBusOutcome PublishToQueue(string queueName, BusMessage message, string? account) =>
        PublishToQueue(queueName, message, account, onlyWhenConsumed: false);

    /// <summary>
    /// Puts <paramref name="message"/> straight into one named queue as
    /// <see cref="PublishToQueue(string, BusMessage, string?)"/> does, for a server sending outside
    /// a <see cref="BusConnection"/>: every change and out-of-space fault it causes names
    /// <paramref name="exchange"/> (ADR-0124, decisions 1 and 4).
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message. The bus keeps its own copy of every byte.</param>
    /// <param name="account">The sender's account, or <see langword="null"/> for an anonymous one.</param>
    /// <param name="exchange">The exchange being served, or <see langword="null"/> when none is.</param>
    /// <returns>As <see cref="PublishToQueue(string, BusMessage, string?)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queueName"/> or
    /// <paramref name="message"/> is <see langword="null"/>.</exception>
    public MessageBusOutcome PublishToQueue(string queueName, BusMessage message, string? account, BusExchange? exchange) =>
        PublishToQueue(queueName, message, account, onlyWhenConsumed: false, exchange);

    /// <summary>
    /// Puts <paramref name="message"/> straight into one named queue as
    /// <see cref="PublishToQueue(string, BusMessage, string?, bool)"/> does, naming
    /// <paramref name="exchange"/> on every change and out-of-space fault it causes (ADR-0124,
    /// decisions 1 and 4).
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message. The bus keeps its own copy of every byte.</param>
    /// <param name="account">The sender's account, or <see langword="null"/> for an anonymous one.</param>
    /// <param name="onlyWhenConsumed">Whether the queue takes the message only when a consumer of it
    /// could take it now.</param>
    /// <param name="exchange">The exchange being served, or <see langword="null"/> when none is.</param>
    /// <returns>As <see cref="PublishToQueue(string, BusMessage, string?, bool)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queueName"/> or
    /// <paramref name="message"/> is <see langword="null"/>.</exception>
    public MessageBusOutcome PublishToQueue(string queueName, BusMessage message, string? account, bool onlyWhenConsumed, BusExchange? exchange) =>
        RunAs(exchange, () => PublishToQueue(queueName, message, account, onlyWhenConsumed));

    /// <summary>
    /// Puts <paramref name="message"/> straight into one named queue as
    /// <see cref="PublishToQueue(string, BusMessage, string?)"/> says, and with
    /// <paramref name="onlyWhenConsumed"/> only when one of the queue's consumers could take it now
    /// (AMQP 0-9-1 <c>basic.publish</c>'s <c>immediate</c>, ADR-0112 decision 6).
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message. The bus keeps its own copy of every byte.</param>
    /// <param name="account">The sender's account, or <see langword="null"/> for an anonymous one.</param>
    /// <param name="onlyWhenConsumed">Whether the queue takes the message only when a started,
    /// unstopped consumer of it has room, and delivery credit left if it has a credit
    /// (<see cref="BusQueueConsumer.SetDeliveryCredit"/>).</param>
    /// <returns>As <see cref="PublishToQueue(string, BusMessage, string?)"/>, and
    /// <see cref="MessageBusOutcome.NoReadyConsumer"/> when <paramref name="onlyWhenConsumed"/> found
    /// no consumer able to take it. <see cref="MessageBusOutcome.QueueFull"/> also answers a send to an
    /// existing queue whose <see cref="QueueChangeName"/> an out-of-space rule of the fault plan
    /// matches (ADR-0124, decision 4); the plan is asked only when the queue exists and the message
    /// has not expired.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queueName"/> or
    /// <paramref name="message"/> is <see langword="null"/>.</exception>
    public MessageBusOutcome PublishToQueue(string queueName, BusMessage message, string? account, bool onlyWhenConsumed)
    {
        ArgumentNullException.ThrowIfNull(queueName);
        ArgumentNullException.ThrowIfNull(message);
        if (message.PayloadAndNativeFormBytes > MaxMessageBytes)
        {
            return MessageBusOutcome.MessageTooLarge;
        }

        if (!accessPolicy.MayUseQueue(account, TopicAccessRights.Publish, queueName))
        {
            return MessageBusOutcome.AccessDenied;
        }

        var now = timeProvider.GetUtcNow();
        var published = Copy(message, now);
        var isOutOfSpace = !IsExpired(published, now) && TakesDirectSends(queueName) && IsOutOfSpace(account, QueueChangeName(queueName));
        return ChangeState(() =>
            DirectSendTarget(queueName) is not { } queue ? MessageBusOutcome.UnknownQueue
            : IsExpired(published, now) ? MessageBusOutcome.Succeeded
            : isOutOfSpace ? MessageBusOutcome.QueueFull
            : onlyWhenConsumed && !queue.HasConsumerWithRoomFor(published) ? MessageBusOutcome.NoReadyConsumer
            : Enqueue(queue, published, now));
    }

    private bool TakesDirectSends(string queueName)
    {
        lock (stateLock)
        {
            return DirectSendTarget(queueName) is not null;
        }
    }

    // Called with the lock held. A queue carrying a subscription description is no target: it holds
    // what its topic binding copies in, so the sub right its consumer needs on that filter covers it.
    private NamedQueue? DirectSendTarget(string queueName) =>
        queues.GetValueOrDefault(queueName) is { SubscriptionDescription: null } queue ? queue : null;

    internal BusQueueDeclareResult DeclareQueue(BusConnection connection, string name, BusQueueFlags flags, string? subscriptionDescription, string? excludedPublisherName)
    {
        if (name.Length == 0)
        {
            return new(MessageBusOutcome.InvalidQueueName, 0, 0);
        }

        lock (stateLock)
        {
            ObjectDisposedException.ThrowIf(connection.IsClosed, connection);
            if (queues.TryGetValue(name, out var existing))
            {
                var redeclared = Redeclare(connection, existing, flags, subscriptionDescription);
                if (redeclared.Outcome is MessageBusOutcome.Succeeded)
                {
                    ExcludePublisher(existing, excludedPublisherName);
                    RememberDescribingDeclarer(existing, connection, subscriptionDescription);
                }

                return redeclared;
            }

            if (queues.Count >= MaxQueues)
            {
                return new(MessageBusOutcome.TooManyQueues, 0, 0);
            }

            var queue = new NamedQueue(name, flags, flags.Exclusive ? connection : null) { SubscriptionDescription = subscriptionDescription, ExcludedPublisherName = excludedPublisherName };
            RememberDescribingDeclarer(queue, connection, subscriptionDescription);
            queues.Add(name, queue);
            queuesVersion++;
            PublishQueueChange(StoreChange.Written, name, byteCount: null);
            return new(MessageBusOutcome.Succeeded, 0, 0);
        }
    }

    // requiredDescription, when not null, is the subscription description the queue must carry now, judged
    // under the lock the binding changes under (ADR-0146, Amendment 16).
    internal MessageBusOutcome BindQueue(BusConnection connection, string queueName, string filter, bool bind, string? requiredDescription = null)
    {
        if (!CanonicalTopicName.IsValidFilter(filter))
        {
            return MessageBusOutcome.InvalidFilter;
        }

        if (bind && !accessPolicy.MaySubscribe(connection.Account, filter))
        {
            return MessageBusOutcome.AccessDenied;
        }

        lock (stateLock)
        {
            var (outcome, queue) = Access(connection, queueName);
            if (queue is null)
            {
                return outcome;
            }

            if (requiredDescription is not null && !string.Equals(queue.SubscriptionDescription, requiredDescription, StringComparison.Ordinal))
            {
                return MessageBusOutcome.QueueDescriptionDiffers;
            }

            if (!(bind ? queue.TakesBinding(connection, filter) : queue.TakesUnbinding))
            {
                return MessageBusOutcome.AccessDenied;
            }

            if (bind)
            {
                queue.Bind(filter);
            }
            else
            {
                queue.Unbind(filter);
            }

            queuesVersion++;

            return outcome;
        }
    }

    internal BusQueueInspectResult InspectQueue(BusConnection connection, string queueName)
    {
        lock (stateLock)
        {
            var (outcome, queue) = Access(connection, queueName);
            return queue is null ? new(outcome, 0, 0) : new(outcome, queue.ReadyCount, queue.ActiveConsumerCount, queue.SubscriptionDescription);
        }
    }

    internal BusQueueRemovalResult PurgeQueue(BusConnection connection, string queueName)
    {
        lock (stateLock)
        {
            var (outcome, queue) = AccessMessages(connection, queueName);
            if (queue is null)
            {
                return new(outcome, 0);
            }

            var (count, bytes) = queue.RemoveAllReady();
            queuedBytes -= bytes;
            queuesVersion++;
            if (count > 0)
            {
                PublishQueueChange(StoreChange.Deleted, queueName, bytes);
            }

            return new(outcome, count);
        }
    }

    internal BusQueueRemovalResult DeleteQueue(BusConnection connection, string queueName, bool ifUnused, bool ifEmpty) =>
        DeleteQueueUnlessRefused(
            connection,
            queueName,
            queue => SubscriptionFiltersAllow(connection.Account, queue)
                ? queue.DeleteRefusal(ifUnused, ifEmpty)
                : MessageBusOutcome.AccessDenied);

    // The refusal is asked under the lock the delete happens under, so the queue it judged is the one deleted.
    private BusQueueRemovalResult DeleteQueueUnlessRefused(BusConnection connection, string queueName, Func<NamedQueue, MessageBusOutcome> refusalOf)
    {
        if (declaredQueueNames.Contains(queueName))
        {
            return new(MessageBusOutcome.AccessDenied, 0);
        }

        lock (stateLock)
        {
            var (outcome, queue) = Access(connection, queueName);
            if (queue is null)
            {
                return new(outcome, 0);
            }

            var refusal = refusalOf(queue);
            if (refusal is not MessageBusOutcome.Succeeded)
            {
                return new(refusal, 0);
            }

            var count = queue.MessageCount;
            Delete(queue);
            return new(outcome, count);
        }
    }

    internal BusGetResult GetFromQueue(BusConnection connection, string queueName)
    {
        if (!accessPolicy.MayUseQueue(connection.Account, TopicAccessRights.Subscribe, queueName))
        {
            return new(MessageBusOutcome.AccessDenied, null, 0);
        }

        return ChangeState(() =>
        {
            var (outcome, queue) = AccessMessages(connection, queueName);
            if (queue is null)
            {
                return new BusGetResult(outcome, null, 0);
            }

            var holder = queue.GetHolderOf(connection) ?? AddGetHolder(connection, queue);
            var (delivery, droppedBytes, droppedLengths) = queue.TakeOne(holder, timeProvider.GetUtcNow());
            queuedBytes -= droppedBytes;
            PublishExpiredDrops(queueName, droppedLengths);
            queuesVersion++;
            if (delivery is not null)
            {
                PublishQueueChange(StoreChange.Delivered, queueName, delivery.Message.Payload.Length);
            }

            return new BusGetResult(outcome, delivery, queue.ReadyCount);
        });
    }

    internal MessageBusOutcome SettleGet(BusConnection connection, string queueName, long deliveryTag, bool acknowledge, bool requeue)
    {
        BusQueueConsumer? holder;
        lock (stateLock)
        {
            ObjectDisposedException.ThrowIf(connection.IsClosed, connection);
            holder = queues.GetValueOrDefault(queueName)?.GetHolderOf(connection);
        }

        return holder is null ? MessageBusOutcome.UnknownDeliveryTag
            : acknowledge ? Acknowledge(holder, deliveryTag)
            : Reject(holder, deliveryTag, requeue);
    }

    internal BusConsumeResult Consume(BusConnection connection, string queueName, Action<BusQueueDelivery> deliver, int maxUnacknowledged, bool exclusive, Func<BusMessage, bool>? accepts)
    {
        if (!accessPolicy.MayUseQueue(connection.Account, TopicAccessRights.Subscribe, queueName))
        {
            return new(MessageBusOutcome.AccessDenied, null);
        }

        lock (stateLock)
        {
            var (outcome, queue) = AccessMessages(connection, queueName);
            return queue is null
                ? new(outcome, null)
                : AddDeliveringConsumer(connection, queue, deliver, maxUnacknowledged, exclusive, accepts);
        }
    }

    // Called with the lock held, once the caller may consume the queue.
    private BusConsumeResult AddDeliveringConsumer(
        BusConnection connection, NamedQueue queue, Action<BusQueueDelivery> deliver, int maxUnacknowledged, bool exclusive, Func<BusMessage, bool>? accepts)
    {
        if (exclusive ? queue.ActiveConsumerCount > 0 : queue.IsConsumedExclusively)
        {
            return new(MessageBusOutcome.ExclusiveConsumeRefused, null);
        }

        if (connection.SubscriptionCount >= MaxSubscriptionsPerConnection)
        {
            return new(MessageBusOutcome.TooManySubscriptions, null);
        }

        var consumer = new BusQueueConsumer(this, connection, queue, maxUnacknowledged, deliver) { IsExclusive = exclusive, Predicate = accepts };
        queue.AddConsumer(consumer);
        connection.SubscriptionCount++;
        return new(MessageBusOutcome.Succeeded, consumer);
    }

    internal void StartConsumer(BusQueueConsumer consumer) => ChangeState(() =>
    {
        consumer.IsStarted = true;
        Dispatch(consumer.Queue, timeProvider.GetUtcNow());
        return true;
    });

    internal MessageBusOutcome Acknowledge(BusQueueConsumer consumer, long deliveryTag) =>
        Settle(consumer, deliveryTag, requeue: false, StoreChange.Acknowledged);

    internal MessageBusOutcome Reject(BusQueueConsumer consumer, long deliveryTag, bool requeue) =>
        Settle(consumer, deliveryTag, requeue, StoreChange.Deleted);

    internal void Recover(BusQueueConsumer consumer) => ChangeState(() =>
    {
        RequeueAll(consumer);
        Dispatch(consumer.Queue, timeProvider.GetUtcNow());
        return true;
    });

    internal void SetDeliveryCredit(BusQueueConsumer consumer, uint credit) => ChangeState(() =>
    {
        if (consumer.IsActive)
        {
            foreach (var message in consumer.LimitDeliveryCredit(credit))
            {
                consumer.Queue.Requeue(message);
            }

            Dispatch(consumer.Queue, timeProvider.GetUtcNow());
        }

        return true;
    });

    internal BusQueueDelivery? ClaimDelivery(BusQueueConsumer consumer) => ChangeState(() =>
    {
        var delivery = consumer.ClaimFirstHeld();
        if (delivery is not null)
        {
            queuesVersion++;
            PublishQueueChange(StoreChange.Delivered, delivery.QueueName, delivery.Message.Payload.Length);
        }

        return delivery;
    });

    internal void Cancel(BusQueueConsumer consumer) => ChangeState(() =>
    {
        End(consumer);
        return true;
    });

    internal void StopConsumer(BusQueueConsumer consumer)
    {
        lock (stateLock)
        {
            consumer.IsStopped = true;
        }
    }

    private BusQueueConsumer AddGetHolder(BusConnection connection, NamedQueue queue)
    {
        var holder = new BusQueueConsumer(this, connection, queue, 0, deliver: null) { IsGetHolder = true };
        queue.AddConsumer(holder);
        return holder;
    }

    private (MessageBusOutcome Outcome, NamedQueue? Queue) Access(BusConnection connection, string queueName)
    {
        ObjectDisposedException.ThrowIf(connection.IsClosed, connection);
        return !queues.TryGetValue(queueName, out var queue) ? (MessageBusOutcome.UnknownQueue, null)
            : queue.IsLockedAgainst(connection) ? (MessageBusOutcome.QueueLocked, null)
            : (MessageBusOutcome.Succeeded, queue);
    }

    private static BusQueueDeclareResult Redeclare(BusConnection connection, NamedQueue existing, BusQueueFlags flags, string? subscriptionDescription) =>
        existing.IsLockedAgainst(connection) ? new(MessageBusOutcome.QueueLocked, 0, 0)
        : existing.Flags != flags ? new(MessageBusOutcome.QueueFlagsDiffer, 0, 0)
        : subscriptionDescription is not null && !string.Equals(subscriptionDescription, existing.SubscriptionDescription, StringComparison.Ordinal)
            ? new(MessageBusOutcome.QueueDescriptionDiffers, 0, 0)
        : new(MessageBusOutcome.Succeeded, existing.ReadyCount, existing.ActiveConsumerCount);

    // A batch passes the bound queues its plan found full, so each is refused as planned and the
    // queues never hold more than the plan counted on (MessageBus.Batch.cs). A queue excluding the
    // publisher is passed over entirely: no copy, no count, no change (ADR-0146, Amendment 3).
    private (int QueuedCount, int FullQueueCount, int UnconsumedQueueCount) CopyIntoBoundQueues(BusMessage published, string[] topicLevels, BusConnection? publisher, DateTimeOffset now, bool onlyToConsumedQueues, HashSet<NamedQueue> queuesFullByPlan)
    {
        var queuedCount = 0;
        var fullQueueCount = 0;
        var unconsumedQueueCount = 0;
        foreach (var queue in queues.Values.Where(queue => queue.TakesCopyOf(topicLevels, publisher)))
        {
            if (onlyToConsumedQueues && !queue.HasConsumerWithRoomFor(published))
            {
                unconsumedQueueCount++;
            }
            else if (WasPlannedFull(queuesFullByPlan, queue) || Enqueue(queue, published, now) is not MessageBusOutcome.Succeeded)
            {
                fullQueueCount++;
            }
            else
            {
                queuedCount++;
            }
        }

        return (queuedCount, fullQueueCount, unconsumedQueueCount);
    }

    // A plan that found the queue full refuses it without asking Enqueue; the plan mirrors Enqueue's
    // bounds, so a queue it let through is never refused by Enqueue within a batch.
    private static bool WasPlannedFull(HashSet<NamedQueue> queuesFullByPlan, NamedQueue queue) =>
        queuesFullByPlan.Contains(queue);

    private MessageBusOutcome Enqueue(NamedQueue queue, BusMessage published, DateTimeOffset now)
    {
        var length = published.PayloadAndNativeFormBytes;
        if (queue.MessageCount >= MaxMessagesPerQueue || queuedBytes + length > MaxQueuedBytes)
        {
            return MessageBusOutcome.QueueFull;
        }

        queue.Enqueue(published);
        queuedBytes += length;
        PublishQueueChange(StoreChange.Enqueued, queue.Name, published.Payload.Length);
        Dispatch(queue, now);
        return MessageBusOutcome.Succeeded;
    }

    // One Deleted change per expired message dropped, named for the queue, with its payload length.
    private void PublishExpiredDrops(string queueName, List<int> payloadLengths)
    {
        foreach (var length in payloadLengths)
        {
            PublishQueueChange(StoreChange.Deleted, queueName, length);
        }
    }

    private void Dispatch(NamedQueue queue, DateTimeOffset now)
    {
        queuesVersion++;
        var (deliveries, droppedBytes, droppedLengths) = queue.Dispatch(now);
        queuedBytes -= droppedBytes;
        PublishExpiredDrops(queue.Name, droppedLengths);
        if (deliveries.Count > 0)
        {
            EnqueueDelivery(() => DeliverToConsumers(deliveries));
        }
    }

    // A held delivery publishes Delivered when its consumer claims it, not here.
    private void DeliverToConsumers(List<(BusQueueConsumer Consumer, BusQueueDelivery Delivery, bool IsHeld)> deliveries)
    {
        foreach (var (consumer, delivery, isHeld) in deliveries)
        {
            if (consumer.Deliver(delivery) && !isHeld)
            {
                PublishQueueChange(StoreChange.Delivered, delivery.QueueName, delivery.Message.Payload.Length);
            }
        }
    }

    // The change a settle that drops the message publishes: Acknowledged, or Deleted for a reject.
    private MessageBusOutcome Settle(BusQueueConsumer consumer, long deliveryTag, bool requeue, StoreChange droppedChange) => ChangeState(() =>
    {
        if (consumer.RemoveUnacknowledged(deliveryTag) is not { } message)
        {
            return MessageBusOutcome.UnknownDeliveryTag;
        }

        if (requeue)
        {
            consumer.Queue.Requeue(message);
        }
        else
        {
            queuedBytes -= message.Message.PayloadAndNativeFormBytes;
            PublishQueueChange(droppedChange, consumer.QueueName, message.Message.Payload.Length);
        }

        Dispatch(consumer.Queue, timeProvider.GetUtcNow());
        return MessageBusOutcome.Succeeded;
    });

    private static void RequeueAll(BusQueueConsumer consumer)
    {
        foreach (var message in consumer.RemoveAllUnacknowledged())
        {
            consumer.Queue.Requeue(message);
        }
    }

    private void End(BusQueueConsumer consumer)
    {
        if (!consumer.IsActive)
        {
            return;
        }

        consumer.Deactivate();
        RequeueAll(consumer);
        var queue = consumer.Queue;
        queue.RemoveConsumer(consumer);
        CountEnded(consumer);
        if (queue.Flags.AutoDelete && queue.Consumers.All(remaining => remaining.IsGetHolder))
        {
            Delete(queue);
        }
        else
        {
            Dispatch(queue, timeProvider.GetUtcNow());
        }
    }

    private void Delete(NamedQueue queue)
    {
        queuesVersion++;
        EndConsumersDroppingTheirMessages(queue);
        queuedBytes -= queue.RemoveAllReady().Bytes;
        queues.Remove(queue.Name);
        PublishQueueChange(StoreChange.Deleted, queue.Name, byteCount: null);
    }

    // Ends every consumer and get holder of the queue without putting back what each holds, as a
    // delete does, and without deleting an auto-delete queue left with none.
    private void EndConsumersDroppingTheirMessages(NamedQueue queue)
    {
        foreach (var consumer in queue.Consumers.ToList())
        {
            consumer.Deactivate();
            queuedBytes -= NamedQueue.QueuedBytes(consumer.RemoveAllUnacknowledged());
            queue.RemoveConsumer(consumer);
            CountEnded(consumer);
        }
    }

    private static void CountEnded(BusQueueConsumer consumer)
    {
        if (!consumer.IsGetHolder)
        {
            consumer.Connection.SubscriptionCount--;
        }
    }

    private void EndQueuesOf(BusConnection connection)
    {
        foreach (var consumer in queues.Values.SelectMany(queue => queue.Consumers).Where(consumer => consumer.Connection == connection).ToList())
        {
            End(consumer);
        }

        foreach (var queue in queues.Values.Where(queue => queue.Owner == connection).ToList())
        {
            Delete(queue);
        }

        // A closed connection binds nothing more, so no queue keeps it as a declarer.
        foreach (var queue in queues.Values)
        {
            queue.ForgetDescribingDeclarer(connection);
        }
    }
}
