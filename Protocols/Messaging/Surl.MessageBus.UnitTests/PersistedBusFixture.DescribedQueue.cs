using System.Buffers.Binary;
using System.Text;

namespace Surl.MessageBus;

/// <summary>
/// Planting a queue index that holds a subscription queue bound to any filters, which no bus call
/// can make of one with several (ADR-0146, Amendment 13, item 6).
/// </summary>
internal sealed partial class PersistedBusFixture
{
    /// <summary>
    /// Writes the queue index as holding one durable queue carrying
    /// <paramref name="subscriptionDescription"/>, bound to <paramref name="filters"/> and holding
    /// no message.
    /// </summary>
    public void WriteDescribedQueueIndex(string queueName, string subscriptionDescription, params string[] filters) =>
        Write(
            Files.QueueIndexPath,
            [
                .. "SURL-BUS-QUEUES-2\n"u8,
                .. Count(1),
                .. CountedText(queueName),
                1,
                .. CountedText(subscriptionDescription),
                .. Count(filters.Length),
                .. filters.SelectMany(CountedText),
                .. Count(0),
            ]);

    private static byte[] CountedText(string text) => [.. Count(Encoding.UTF8.GetByteCount(text)), .. Encoding.UTF8.GetBytes(text)];

    private static byte[] Count(int count)
    {
        var bytes = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(bytes, count);
        return bytes;
    }
}
