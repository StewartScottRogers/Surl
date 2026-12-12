namespace Surl.Otlp;

/// <summary>
/// Hand-assembly of protobuf test bytes from .proto field numbers: a tag is (field number &lt;&lt; 3) | wire type, a varint is
/// 7 bits a byte least significant first, a length-delimited field is tag, length, content, fixed64 and fixed32 are little endian.
/// </summary>
internal static class ProtoBytes
{
    public static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    public static byte[] VarintField(int field, ulong value) => [.. Varint((ulong)(field << 3)), .. Varint(value)];

    public static byte[] Fixed64Field(int field, ulong value) => [.. Varint((ulong)((field << 3) | 1)), .. BitConverter.GetBytes(value)];

    public static byte[] Fixed32Field(int field, uint value) => [.. Varint((ulong)((field << 3) | 5)), .. BitConverter.GetBytes(value)];

    public static byte[] LenField(int field, params byte[][] parts)
    {
        var content = parts.SelectMany(part => part).ToArray();
        return [.. Varint((ulong)((field << 3) | 2)), .. Varint((ulong)content.Length), .. content];
    }

    public static byte[] StringField(int field, string text) => LenField(field, System.Text.Encoding.UTF8.GetBytes(text));

    public static byte[] DoubleField(int field, double value) => Fixed64Field(field, BitConverter.DoubleToUInt64Bits(value));

    /// <summary>A bare little-endian fixed64, one element of a packed <c>repeated fixed64</c>.</summary>
    public static byte[] Raw64(ulong value) => BitConverter.GetBytes(value);

    /// <summary>A bare little-endian double, one element of a packed <c>repeated double</c>.</summary>
    public static byte[] RawDouble(double value) => BitConverter.GetBytes(value);

    public static byte[] Repeat(byte value, int count) => Enumerable.Repeat(value, count).ToArray();
}
