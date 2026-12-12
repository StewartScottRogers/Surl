using System.Text;

namespace Surl.ObliviousHttp;

/// <summary>Reads Binary HTTP messages (RFC 9292) without throwing: a message the RFC calls invalid is a named malformation.</summary>
public static class BinaryHttpReader
{
    /// <summary>
    /// Reads one request, known-length (framing indicator 0) or indeterminate-length (2). Empty trailing parts may be missing
    /// (RFC 9292 section 3.8), and so may a known-length message's empty field section when the message ends right after its control
    /// data, as RFC 9458 Appendix A's request does. The bytes after the trailer section must all be zero.
    /// </summary>
    /// <param name="message">The whole message.</param>
    /// <param name="limits">What the message may hold; <see langword="null"/> takes <see cref="BinaryHttpLimits"/>'s defaults.</param>
    /// <returns>The request, or the reason the message is invalid.</returns>
    public static BinaryHttpDecoding<BinaryHttpRequest> ReadRequest(ReadOnlySpan<byte> message, BinaryHttpLimits? limits = null)
    {
        var cursor = new MessageCursor(message);
        var malformation = ReadRequest(ref cursor, limits ?? new BinaryHttpLimits(), out var request);
        return new BinaryHttpDecoding<BinaryHttpRequest>(request, malformation);
    }

    private static BinaryHttpMalformation ReadRequest(ref MessageCursor cursor, BinaryHttpLimits limits, out BinaryHttpRequest? request)
    {
        request = null;
        var malformation = ReadRequestFramingIndicator(ref cursor, out var indeterminate);
        if (malformation != BinaryHttpMalformation.None)
        {
            return malformation;
        }

        malformation = ReadRequestControlData(ref cursor, out var controlData);
        if (malformation != BinaryHttpMalformation.None)
        {
            return malformation;
        }

        malformation = ReadFieldSection(ref cursor, indeterminate, isTrailerSection: false, limits, out var fields);
        if (malformation != BinaryHttpMalformation.None)
        {
            return malformation;
        }

        malformation = ReadContent(ref cursor, indeterminate, limits, out var content);
        if (malformation != BinaryHttpMalformation.None)
        {
            return malformation;
        }

        malformation = ReadFieldSection(ref cursor, indeterminate, isTrailerSection: true, limits, out var trailers);
        if (malformation != BinaryHttpMalformation.None)
        {
            return malformation;
        }

        if (cursor.Remaining.IndexOfAnyExcept((byte)0) >= 0)
        {
            return BinaryHttpMalformation.NonZeroPadding;
        }

        request = new BinaryHttpRequest(controlData[0], controlData[1], controlData[2], controlData[3], fields, content, trailers);
        return BinaryHttpMalformation.None;
    }

    private static BinaryHttpMalformation ReadRequestFramingIndicator(ref MessageCursor cursor, out bool indeterminate)
    {
        indeterminate = false;
        if (!cursor.TryReadVariableLengthInteger(out var framingIndicator))
        {
            return BinaryHttpMalformation.Truncated;
        }

        indeterminate = framingIndicator == 2;
        return framingIndicator is 0 or 2 ? BinaryHttpMalformation.None : BinaryHttpMalformation.BadFramingIndicator;
    }

    private static BinaryHttpMalformation ReadRequestControlData(ref MessageCursor cursor, out string[] controlData)
    {
        controlData = new string[4];
        for (var index = 0; index < controlData.Length; index++)
        {
            if (!cursor.TryReadLengthPrefixed(out var text))
            {
                return BinaryHttpMalformation.Truncated;
            }

            controlData[index] = Encoding.Latin1.GetString(text);
        }

        return BinaryHttpFieldRules.ValidateRequestControlData(controlData[0], controlData[1]);
    }

    private static BinaryHttpMalformation ReadFieldSection(
        ref MessageCursor cursor, bool indeterminate, bool isTrailerSection, BinaryHttpLimits limits, out List<BinaryHttpField> fields)
    {
        fields = [];
        var pseudoFieldsAllowed = !isTrailerSection;
        if (cursor.AtEnd && (isTrailerSection || !indeterminate))
        {
            return BinaryHttpMalformation.None;
        }

        if (indeterminate)
        {
            return ReadFieldLines(ref cursor, indeterminate: true, pseudoFieldsAllowed, limits, fields);
        }

        if (!cursor.TryReadLengthPrefixed(out var section))
        {
            return BinaryHttpMalformation.Truncated;
        }

        var sectionCursor = new MessageCursor(section);
        return ReadFieldLines(ref sectionCursor, indeterminate: false, pseudoFieldsAllowed, limits, fields);
    }

    private static BinaryHttpMalformation ReadFieldLines(
        ref MessageCursor lines, bool indeterminate, bool pseudoFieldsAllowed, BinaryHttpLimits limits, List<BinaryHttpField> fields)
    {
        var ordinaryFieldSeen = false;
        while (indeterminate || !lines.AtEnd)
        {
            if (!lines.TryReadVariableLengthInteger(out var nameLength))
            {
                return BinaryHttpMalformation.Truncated;
            }

            if (indeterminate && nameLength == 0)
            {
                return BinaryHttpMalformation.None;
            }

            var malformation = ReadFieldLine(ref lines, nameLength, pseudoFieldsAllowed, limits, fields, ref ordinaryFieldSeen);
            if (malformation != BinaryHttpMalformation.None)
            {
                return malformation;
            }
        }
        return BinaryHttpMalformation.None;
    }

    private static BinaryHttpMalformation ReadFieldLine(
        ref MessageCursor lines,
        ulong nameLength,
        bool pseudoFieldsAllowed,
        BinaryHttpLimits limits,
        List<BinaryHttpField> fields,
        ref bool ordinaryFieldSeen)
    {
        if (fields.Count >= limits.MaxFieldLines)
        {
            return BinaryHttpMalformation.TooLarge;
        }

        if (!lines.TryTake(nameLength, out var name) || !lines.TryReadLengthPrefixed(out var value))
        {
            return BinaryHttpMalformation.Truncated;
        }

        var field = new BinaryHttpField(Encoding.Latin1.GetString(name), Encoding.Latin1.GetString(value));
        var malformation = BinaryHttpFieldRules.ValidateField(field, pseudoFieldsAllowed, ref ordinaryFieldSeen);
        if (malformation == BinaryHttpMalformation.None)
        {
            fields.Add(field);
        }

        return malformation;
    }

    private static BinaryHttpMalformation ReadContent(ref MessageCursor cursor, bool indeterminate, BinaryHttpLimits limits, out byte[] content)
    {
        content = [];
        if (cursor.AtEnd)
        {
            return BinaryHttpMalformation.None;
        }

        if (!indeterminate)
        {
            return ReadKnownLengthContent(ref cursor, limits, out content);
        }

        using var chunks = new MemoryStream();
        while (true)
        {
            if (!cursor.TryReadVariableLengthInteger(out var chunkLength))
            {
                return BinaryHttpMalformation.Truncated;
            }

            if (chunkLength == 0)
            {
                content = chunks.ToArray();
                return BinaryHttpMalformation.None;
            }

            if (chunkLength > (ulong)Math.Max(0L, limits.MaxContentBytes - chunks.Length))
            {
                return BinaryHttpMalformation.TooLarge;
            }

            if (!cursor.TryTake(chunkLength, out var chunk))
            {
                return BinaryHttpMalformation.Truncated;
            }

            chunks.Write(chunk);
        }
    }

    private static BinaryHttpMalformation ReadKnownLengthContent(ref MessageCursor cursor, BinaryHttpLimits limits, out byte[] content)
    {
        content = [];
        if (!cursor.TryReadVariableLengthInteger(out var length))
        {
            return BinaryHttpMalformation.Truncated;
        }

        if (length > (ulong)Math.Max(0, limits.MaxContentBytes))
        {
            return BinaryHttpMalformation.TooLarge;
        }

        if (!cursor.TryTake(length, out var taken))
        {
            return BinaryHttpMalformation.Truncated;
        }

        content = taken.ToArray();
        return BinaryHttpMalformation.None;
    }
}
