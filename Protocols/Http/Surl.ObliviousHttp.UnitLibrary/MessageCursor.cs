namespace Surl.ObliviousHttp;

/// <summary>A position in the bytes of one message; nothing is believed until the bytes it names are there.</summary>
internal ref struct MessageCursor
{
    private readonly ReadOnlySpan<byte> _bytes;
    private int _position;

    public MessageCursor(ReadOnlySpan<byte> bytes)
    {
        _bytes = bytes;
        _position = 0;
    }

    public readonly bool AtEnd => _position == _bytes.Length;

    public readonly ReadOnlySpan<byte> Remaining => _bytes[_position..];

    public bool TryReadVariableLengthInteger(out ulong value)
    {
        if (!VariableLengthInteger.TryRead(Remaining, out value, out var bytesRead))
        {
            return false;
        }

        _position += bytesRead;
        return true;
    }

    public bool TryTake(ulong length, out ReadOnlySpan<byte> taken)
    {
        taken = default;
        if (length > (ulong)(_bytes.Length - _position))
        {
            return false;
        }

        taken = _bytes.Slice(_position, (int)length);
        _position += (int)length;
        return true;
    }

    public bool TryReadLengthPrefixed(out ReadOnlySpan<byte> taken)
    {
        taken = default;
        return TryReadVariableLengthInteger(out var length) && TryTake(length, out taken);
    }
}
