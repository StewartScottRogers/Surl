using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

// The message bus's typed members, each a forward to MessageBusStoreRegistration (ADR-0200 decision 5, BL-2481).
public sealed partial class ComposedStores
{
    private MessageBusStoreRegistration BusStore => registry.GetStore<MessageBusStoreRegistration>();

    /// <summary>
    /// Publishes <paramref name="message"/> on the message bus as <see cref="MessageBus.MessageBus.SeedPublish"/>
    /// does, then saves the bus, so a bus on disk holds it too.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Not observed: a message the bus took is saved all the same.</param>
    /// <returns>The publish's outcome.</returns>
    /// <exception cref="IOException">The bus is on disk and a file cannot be written; the message
    /// stays in memory and the next save writes it.</exception>
    public Task<BusPublishResult> SeedPublishAsync(BusMessage message, CancellationToken cancellationToken) =>
        BusStore.SeedPublishAsync(message, cancellationToken);

    /// <summary>
    /// Puts <paramref name="message"/> into the named queue as <see cref="MessageBus.MessageBus.SeedEnqueue"/>
    /// does, then saves the bus, so a bus on disk holds it too.
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Not observed: a message the bus took is saved all the same.</param>
    /// <returns>The outcome, such as <see cref="MessageBusOutcome.UnknownQueue"/>.</returns>
    /// <exception cref="IOException">The bus is on disk and a file cannot be written.</exception>
    public Task<MessageBusOutcome> SeedEnqueueAsync(string queueName, BusMessage message, CancellationToken cancellationToken) =>
        BusStore.SeedEnqueueAsync(queueName, message, cancellationToken);

    /// <summary>
    /// Lists a queue's ready messages in delivery order, one page at a time, as
    /// <see cref="MessageBus.MessageBus.BrowseQueue"/> does. Consumes, acknowledges and counts nothing,
    /// publishes nothing, asks no fault rule, and works on a <c>--directory</c> bus (ADR-0164, decisions 1 to 3).
    /// </summary>
    /// <param name="queueName">The queue's name.</param>
    /// <param name="afterPosition">The position of the last message seen; -1 starts at the first.</param>
    /// <param name="limit">The most messages to return, 1 to 1000 (default 100).</param>
    /// <returns>The page; <see cref="ComposedReadOutcome.NotFound"/> for an unknown queue;
    /// <see cref="ComposedReadOutcome.Refused"/> for a limit outside 1 to 1000 or a position below -1.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queueName"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<ComposedQueuePage> BrowseQueue(string queueName, int afterPosition = -1, int limit = 100) =>
        BusStore.BrowseQueue(queueName, afterPosition, limit);

    /// <summary>
    /// Reads a topic's retained message without dropping it, as <see cref="MessageBus.MessageBus.GetRetainedMessage"/>
    /// does. Publishes nothing and asks no fault rule (ADR-0164, decisions 1 to 3).
    /// </summary>
    /// <param name="topic">The canonical topic name.</param>
    /// <returns>The message; <see cref="ComposedReadOutcome.NotFound"/> when the topic has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="topic"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<BusMessage> ReadRetainedMessage(string topic) =>
        BusStore.ReadRetainedMessage(topic);

    /// <summary>
    /// Reads a topic log's records from an offset, as <see cref="MessageBus.MessageBus.ReadLog"/> does.
    /// Moves no subscription's or group's offset, publishes nothing and asks no fault rule (ADR-0164, decisions 1 to 3).
    /// </summary>
    /// <param name="topic">The canonical topic name.</param>
    /// <param name="fromOffset">The offset of the first record to read; 0 for the oldest the log still holds.</param>
    /// <param name="limit">The most records to return, 1 to 1000 (default 100).</param>
    /// <returns>The page; <see cref="ComposedReadOutcome.NotFound"/> for a topic with no log;
    /// <see cref="ComposedReadOutcome.Refused"/> for a limit outside 1 to 1000 or an offset the log does not hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="topic"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<ComposedLogPage> ReadLog(string topic, long fromOffset = 0, int limit = 100) =>
        BusStore.ReadLog(topic, fromOffset, limit);

    /// <summary>The message bus, for the start and the tests.</summary>
    public MessageBus.MessageBus Bus => BusStore.Bus;
}
