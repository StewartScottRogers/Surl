namespace Surl.Cryptography.Voprf;

/// <summary>Builds the byte strings RFC 9497 hashes: pieces joined, some with a two-byte big-endian length in front.</summary>
internal sealed class ByteTranscript
{
    private readonly List<byte> _bytes = [];

    /// <summary>Appends the bytes as they are.</summary>
    internal ByteTranscript Append(ReadOnlySpan<byte> bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Appends <c>I2OSP(len(bytes), 2) || bytes</c>; the length must fit two bytes.</summary>
    internal ByteTranscript AppendWithLength(ReadOnlySpan<byte> bytes)
    {
        AppendUInt16(bytes.Length);
        return Append(bytes);
    }

    /// <summary>Appends <c>I2OSP(value, 2)</c>; the value must be 0 to 65535.</summary>
    internal ByteTranscript AppendUInt16(int value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, ushort.MaxValue);
        _bytes.Add((byte)(value >> 8));
        _bytes.Add((byte)value);
        return this;
    }

    internal byte[] ToArray() => [.. _bytes];
}
