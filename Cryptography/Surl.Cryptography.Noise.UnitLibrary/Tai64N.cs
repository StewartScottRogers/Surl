namespace Surl.Cryptography.Noise;

/// <summary>The 12-byte <c>TAI64N</c> timestamp of the initiation message (whitepaper section 5.4.2).</summary>
public static class Tai64N
{
    /// <summary>The length of an encoded timestamp, in bytes.</summary>
    public const int Length = 12;

    private const long Tai64Epoch = 0x400000000000000AL;

    private const long NanosecondsPerTick = 100;

    /// <summary>
    /// Big-endian 2^62 + 10 + Unix seconds (the form WireGuard writes), then big-endian nanoseconds within the second.
    /// </summary>
    public static byte[] Encode(DateTimeOffset moment)
    {
        long unixSeconds = moment.ToUnixTimeSeconds();
        long nanoseconds = (moment.UtcTicks % TimeSpan.TicksPerSecond) * NanosecondsPerTick;
        byte[] encoded = new byte[Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(encoded, Tai64Epoch + unixSeconds);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(encoded.AsSpan(8), (int)nanoseconds);
        return encoded;
    }
}
