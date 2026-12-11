namespace Surl.Otlp;

/// <summary>Trace and span ids: raw bytes of a fixed length in protobuf, hex digits in JSON, lowercase hex in the records.</summary>
internal static class OtlpIds
{
    public const int TraceIdBytes = 16;
    public const int SpanIdBytes = 8;

    public static string FromBytes(ReadOnlySpan<byte> bytes, int expectedLength, bool mayBeEmpty)
    {
        if (mayBeEmpty && bytes.IsEmpty)
        {
            return string.Empty;
        }

        return bytes.Length == expectedLength
            ? Convert.ToHexStringLower(bytes)
            : throw new OtlpMalformedException(OtlpMalformed.WrongIdLength);
    }

    public static string FromHex(string hex, int expectedLength, bool mayBeEmpty)
    {
        if (mayBeEmpty && hex.Length == 0)
        {
            return string.Empty;
        }

        if (hex.Length != 2 * expectedLength)
        {
            throw new OtlpMalformedException(OtlpMalformed.WrongIdLength);
        }

        try
        {
            return Convert.ToHexStringLower(Convert.FromHexString(hex));
        }
        catch (FormatException)
        {
            throw new OtlpMalformedException(OtlpMalformed.InvalidHexId);
        }
    }
}
