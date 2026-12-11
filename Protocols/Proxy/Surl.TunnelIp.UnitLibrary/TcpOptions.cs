namespace Surl.TunnelIp;

/// <summary>Reads the options field of a TCP header (RFC 9293 section 3.2); only the maximum segment size is kept.</summary>
internal static class TcpOptions
{
    private const byte EndOfOptionList = 0;
    private const byte NoOperation = 1;
    private const byte MaximumSegmentSize = 2;
    private const int MaximumSegmentSizeLength = 4;

    /// <summary>Walks <paramref name="options"/>; false when an option is malformed. Unknown options are skipped by their length.</summary>
    internal static bool TryReadMaxSegmentSize(ReadOnlySpan<byte> options, out ushort? maxSegmentSize)
    {
        maxSegmentSize = null;
        var index = 0;
        while (index < options.Length && options[index] != EndOfOptionList)
        {
            var length = OptionLength(options, index);
            if (length == 0 || (options[index] == MaximumSegmentSize && length != MaximumSegmentSizeLength))
            {
                return false;
            }

            if (options[index] == MaximumSegmentSize)
            {
                maxSegmentSize = (ushort)((options[index + 2] << 8) | options[index + 3]);
            }

            index += length;
        }

        return true;
    }

    /// <summary>The length of the option at <paramref name="index"/>: 1 for a no-operation, 0 when the option is malformed.</summary>
    private static int OptionLength(ReadOnlySpan<byte> options, int index)
    {
        if (options[index] == NoOperation)
        {
            return 1;
        }

        var hasLengthByte = index + 1 < options.Length;
        var length = hasLengthByte ? options[index + 1] : 0;
        return length >= 2 && index + length <= options.Length ? length : 0;
    }
}
