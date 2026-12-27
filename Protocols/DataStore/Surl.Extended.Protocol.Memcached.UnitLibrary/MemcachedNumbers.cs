using System.Globalization;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>The decimal numbers of command lines and of the values <c>incr</c> and <c>decr</c> change.</summary>
internal static class MemcachedNumbers
{
    /// <summary>Reads a word as an unsigned number up to <paramref name="max"/>, with an optional <c>+</c>.</summary>
    public static bool TryReadUnsigned(ReadOnlySpan<byte> word, ulong max, out ulong number)
    {
        var digits = word.StartsWith("+"u8) ? word[1..] : word;
        return TryReadDigits(digits, out number) && number <= max;
    }

    /// <summary>
    /// Reads a word as memcached's <c>safe_strtol</c> does an <c>exptime</c> or a delay (ADR-0234
    /// Amendment 2): a signed 64-bit number, with an optional <c>+</c> or <c>-</c>, of which the low
    /// 32 bits count, as a signed number.
    /// </summary>
    public static bool TryReadSignedKeepingLow32Bits(ReadOnlySpan<byte> word, out int number)
    {
        var negative = word.StartsWith("-"u8);
        var limit = negative ? 1UL + long.MaxValue : long.MaxValue;
        ulong magnitude;
        var read = negative
            ? TryReadDigits(word[1..], out magnitude) && magnitude <= limit
            : TryReadUnsigned(word, limit, out magnitude);
        number = read ? unchecked((int)(negative ? 0 - magnitude : magnitude)) : 0;
        return read;
    }

    /// <summary>
    /// Reads a word as memcached's <c>safe_strtoul</c> does <c>flags</c> (ADR-0234 Amendment 2): an
    /// unsigned 64-bit number of which the low 32 bits count. A <c>-</c> negates it modulo 2^64, and
    /// the word is refused when the result has its top bit set, so <c>-1</c> is refused.
    /// </summary>
    public static bool TryReadUnsignedKeepingLow32Bits(ReadOnlySpan<byte> word, out uint number)
    {
        var negative = word.StartsWith("-"u8);
        ulong magnitude;
        var read = negative
            ? TryReadDigits(word[1..], out magnitude)
            : TryReadUnsigned(word, ulong.MaxValue, out magnitude);
        var wrapped = unchecked(negative ? 0 - magnitude : magnitude);
        read = read && !(negative && wrapped > long.MaxValue);
        number = read ? unchecked((uint)wrapped) : 0;
        return read;
    }

    /// <summary>
    /// Reads a stored value as memcached's <c>safe_strtoull</c> does (ADR-0234 decision 3): white
    /// space, an optional <c>+</c>, digits within 64 bits, then the end or a white-space byte.
    /// </summary>
    public static bool TryReadStoredNumber(ReadOnlySpan<byte> value, out ulong number)
    {
        var text = value.TrimStart(" \t\n\v\f\r"u8);
        text = text.StartsWith("+"u8) ? text[1..] : text;
        var end = text.IndexOfAny(" \t\n\v\f\r"u8);
        return TryReadDigits(end < 0 ? text : text[..end], out number);
    }

    // The digits are checked first because the framework's parser also takes trailing NUL bytes.
    private static bool TryReadDigits(ReadOnlySpan<byte> digits, out ulong number)
    {
        number = 0;
        return digits.IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0
            && ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
