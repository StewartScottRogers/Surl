using System.Buffers.Binary;
using System.Text;

namespace Surl.Conformance;

/// <summary>
/// The client bytes of the three brokers' held state no host operation reads: an MQTT 5 session (MQTT Version 5.0
/// section 3.1), an AMQP 0-9-1 exchange (the AMQP 0-9-1 specification) and a Kafka idempotent producer's window
/// (the Kafka protocol's Produce request and record batch), each written from its specification.
/// </summary>
internal static class StandInBrokerClientBytes
{
    private const byte SessionExpiryInterval = 0x11;

    /// <summary>Connects as <paramref name="clientId"/> with a new session kept for an hour, then disconnects.</summary>
    /// <param name="broker">The <c>mqtt5</c> listener.</param>
    /// <param name="clientId">The client identifier.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>A task that completes once the broker has closed the connection.</returns>
    public static Task KeepMqtt5SessionAsync(Uri broker, string clientId, CancellationToken cancellationToken) =>
        StandInLoopbackClient.ExchangeAsync(broker, [.. Mqtt5Connect(clientId, cleanStart: true), 0xE0, 0x00], cancellationToken);

    /// <summary>
    /// Whether the broker holds a session for <paramref name="clientId"/>, read from <c>CONNACK</c>'s Session
    /// Present flag and leaving things as they were: a session found is kept, and the one the question itself
    /// makes is ended by a <c>DISCONNECT</c> with a Session Expiry Interval of 0.
    /// </summary>
    /// <param name="broker">The <c>mqtt5</c> listener.</param>
    /// <param name="clientId">The client identifier.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>Whether a session was present.</returns>
    public static async Task<bool> HasMqtt5SessionAsync(Uri broker, string clientId, CancellationToken cancellationToken)
    {
        using var client = await StandInLoopbackClient.ConnectAsync(broker, cancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(Mqtt5Connect(clientId, cleanStart: false), cancellationToken);
        var connack = new byte[3];
        await stream.ReadExactlyAsync(connack, cancellationToken);
        var isPresent = connack[2] == 1;
        byte[] disconnect = isPresent ? [0xE0, 0x00] : [0xE0, 0x07, 0x00, 0x05, SessionExpiryInterval, 0, 0, 0, 0];
        await stream.WriteAsync(disconnect, cancellationToken);
        await StandInLoopbackClient.ReadToEndAsync(stream, cancellationToken);
        return isPresent;
    }

    /// <summary>Declares the direct exchange <paramref name="exchange"/>.</summary>
    /// <param name="broker">The <c>amqp</c> listener.</param>
    /// <param name="exchange">The exchange's name.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>A task that completes once the broker has closed the connection.</returns>
    public static Task DeclareAmqpExchangeAsync(Uri broker, string exchange, CancellationToken cancellationToken) =>
        StandInLoopbackClient.ExchangeAsync(broker, AmqpDeclare(exchange, passive: false), cancellationToken);

    /// <summary>Whether the broker holds the exchange, asked with a passive <c>exchange.declare</c>.</summary>
    /// <param name="broker">The <c>amqp</c> listener.</param>
    /// <param name="exchange">The exchange's name.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>Whether the broker answered <c>exchange.declare-ok</c>.</returns>
    public static async Task<bool> HasAmqpExchangeAsync(Uri broker, string exchange, CancellationToken cancellationToken)
    {
        var answer = await StandInLoopbackClient.ExchangeAsync(broker, AmqpDeclare(exchange, passive: true), cancellationToken);
        byte[] declareOkOnChannelOne = [1, 0, 1, 0, 0, 0, 4, 0, 40, 0, 11, 0xCE];
        return answer.AsSpan().IndexOf(declareOkOnChannelOne) >= 0;
    }

    /// <summary>Produces one record as producer 1 at <paramref name="epoch"/>, sequence 0.</summary>
    /// <param name="broker">The <c>kafka</c> listener.</param>
    /// <param name="epoch">The producer epoch.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>A task that completes once the broker has answered without an error.</returns>
    public static async Task ProduceAsync(Uri broker, short epoch, CancellationToken cancellationToken) =>
        Assert.AreEqual(0, await ProduceForErrorAsync(broker, RecordBatch(epoch), cancellationToken));

    /// <summary>
    /// What the broker knows of producer 1 on the recipe's topic, asked without appending: the batch of epoch 0,
    /// sequence 0 twice in one request is answered 0 (a duplicate) while that batch is in the window, 45 (a new
    /// batch beside its own repeat) when no window is held, and 47 (an old epoch) once a newer epoch produced.
    /// </summary>
    /// <param name="broker">The <c>kafka</c> listener.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>The partition's error code.</returns>
    public static Task<short> ReadProducerWindowAsync(Uri broker, CancellationToken cancellationToken) =>
        ProduceForErrorAsync(broker, [.. RecordBatch(0), .. RecordBatch(0)], cancellationToken);

    private static async Task<short> ProduceForErrorAsync(Uri broker, byte[] records, CancellationToken cancellationToken)
    {
        const string topic = "producers";

        // Produce version 3: no transactional id, acks 1, one topic, partition 0.
        byte[] body =
        [
            .. Int16(0), .. Int16(3), .. Int32(1), .. KafkaString("recipe"),
            .. Int16(-1), .. Int16(1), .. Int32(1000),
            .. Int32(1), .. KafkaString(topic), .. Int32(1), .. Int32(0), .. Int32(records.Length), .. records,
        ];
        using var client = await StandInLoopbackClient.ConnectAsync(broker, cancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync((byte[])[.. Int32(body.Length), .. body], cancellationToken);
        var size = new byte[4];
        await stream.ReadExactlyAsync(size, cancellationToken);
        var answer = new byte[BinaryPrimitives.ReadInt32BigEndian(size)];
        await stream.ReadExactlyAsync(answer, cancellationToken);

        // Correlation id, topic count, the topic, partition count, partition index, then the error code.
        return BinaryPrimitives.ReadInt16BigEndian(answer.AsSpan(4 + 4 + KafkaString(topic).Length + 4 + 4));
    }

    // A magic 2 record batch of producer 1 holding one record with the value "a", its sequence 0.
    private static byte[] RecordBatch(short epoch)
    {
        // Record: length 7, attributes, timestamp delta, offset delta, null key, value "a", no headers (zigzag varints).
        byte[] record = [14, 0, 0, 0, 1, 2, (byte)'a', 0];
        byte[] checkedPart =
        [
            .. Int16(0), .. Int32(0), .. Int64(0), .. Int64(0), .. Int64(1), .. Int16(epoch), .. Int32(0), .. Int32(1), .. record,
        ];
        byte[] afterLength = [.. Int32(0), 2, .. Int32(unchecked((int)Crc32C(checkedPart))), .. checkedPart];
        return [.. Int64(0), .. Int32(afterLength.Length), .. afterLength];
    }

    private static uint Crc32C(byte[] bytes)
    {
        var crc = uint.MaxValue;
        foreach (var next in bytes)
        {
            crc ^= next;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ (0x82F63B78u & (0u - (crc & 1)));
            }
        }

        return ~crc;
    }

    private static byte[] Mqtt5Connect(string clientId, bool cleanStart) =>
    [
        0x10, (byte)(18 + clientId.Length), 0, 4, .. "MQTT"u8, 5, (byte)(cleanStart ? 0x02 : 0x00), 0, 0,
        5, SessionExpiryInterval, .. Int32(3600), .. Int16((short)clientId.Length), .. Encoding.ASCII.GetBytes(clientId),
    ];

    // Protocol header, start-ok (ANONYMOUS), tune-ok, open "/", channel.open, exchange.declare, connection.close.
    private static byte[] AmqpDeclare(string exchange, bool passive) =>
    [
        .. "AMQP"u8, 0, 0, 9, 1,
        .. Method(0, 10, 11, [.. Int32(0), .. ShortString("ANONYMOUS"), .. Int32(0), .. ShortString("en_US")]),
        .. Method(0, 10, 31, [.. Int16(0), .. Int32(0), .. Int16(0)]),
        .. Method(0, 10, 40, [.. ShortString("/"), 0, 0]),
        .. Method(1, 20, 10, ShortString(string.Empty)),
        .. Method(1, 40, 10, [.. Int16(0), .. ShortString(exchange), .. ShortString("direct"), (byte)(passive ? 1 : 0), .. Int32(0)]),
        .. Method(0, 10, 50, [.. Int16(200), .. ShortString("bye"), .. Int16(0), .. Int16(0)]),
    ];

    private static byte[] Method(short channel, short classId, short methodId, byte[] arguments)
    {
        byte[] payload = [.. Int16(classId), .. Int16(methodId), .. arguments];
        return [1, .. Int16(channel), .. Int32(payload.Length), .. payload, 0xCE];
    }

    private static byte[] ShortString(string text) => [(byte)text.Length, .. Encoding.ASCII.GetBytes(text)];

    private static byte[] KafkaString(string text) => [.. Int16((short)text.Length), .. Encoding.ASCII.GetBytes(text)];

    private static byte[] Int16(short value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteInt16BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Int32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Int64(long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        return bytes;
    }
}
