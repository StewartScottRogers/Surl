using System.Buffers.Binary;

namespace Surl.Otlp;

/// <summary>
/// Reads a serialized protobuf message field by field (varint, fixed64, length-delimited, fixed32). This is the library's own
/// copy of the idea in the gRPC server's reader (ADR-0212 decision 1), but it returns a named <see cref="OtlpMalformed" />
/// instead of throwing, refuses groups, and knows no message type: the caller skips a field it does not know.
/// </summary>
internal sealed class ProtobufReader(ReadOnlyMemory<byte> bytes)
{
    public const int MaximumFieldNumber = (1 << 29) - 1;

    private const int MaximumVarintLength = 10;

    private int position;

    public bool IsAtEnd => position == bytes.Length;

    public OtlpMalformed TryReadVarint(out ulong value)
    {
        value = 0;
        for (var index = 0; index < MaximumVarintLength; index++)
        {
            if (IsAtEnd)
            {
                return OtlpMalformed.TruncatedVarint;
            }

            var next = bytes.Span[position++];
            value |= (ulong)(next & 0x7F) << (7 * index);
            if (next < 0x80)
            {
                return OtlpMalformed.None;
            }
        }

        return OtlpMalformed.VarintTooLong;
    }

    public OtlpMalformed TryReadField(out ProtobufField field)
    {
        field = default;
        var failure = TryReadVarint(out var tag);
        if (failure != OtlpMalformed.None)
        {
            return failure;
        }

        var number = tag >> 3;
        return number is 0 or > MaximumFieldNumber
            ? OtlpMalformed.InvalidFieldNumber
            : ReadValue((int)number, (ProtobufWireType)(tag & 7), out field);
    }

    private OtlpMalformed ReadValue(int number, ProtobufWireType wireType, out ProtobufField field)
    {
        field = default;
        switch (wireType)
        {
            case ProtobufWireType.Varint:
                var failure = TryReadVarint(out var varint);
                field = new ProtobufField(number, wireType, varint, default);
                return failure;
            case ProtobufWireType.Fixed64:
                return TryTake(8, out var eight)
                    ? Found(number, wireType, BinaryPrimitives.ReadUInt64LittleEndian(eight.Span), default, out field)
                    : OtlpMalformed.TruncatedField;
            case ProtobufWireType.Fixed32:
                return TryTake(4, out var four)
                    ? Found(number, wireType, BinaryPrimitives.ReadUInt32LittleEndian(four.Span), default, out field)
                    : OtlpMalformed.TruncatedField;
            case ProtobufWireType.LengthDelimited:
                return ReadLengthDelimited(number, out field);
            default:
                return OtlpMalformed.UnsupportedWireType;
        }
    }

    private OtlpMalformed ReadLengthDelimited(int number, out ProtobufField field)
    {
        field = default;
        var failure = TryReadVarint(out var length);
        if (failure != OtlpMalformed.None)
        {
            return failure;
        }

        return TryTake(length, out var content)
            ? Found(number, ProtobufWireType.LengthDelimited, 0, content, out field)
            : OtlpMalformed.TruncatedField;
    }

    private static OtlpMalformed Found(int number, ProtobufWireType wireType, ulong value, ReadOnlyMemory<byte> content, out ProtobufField field)
    {
        field = new ProtobufField(number, wireType, value, content);
        return OtlpMalformed.None;
    }

    private bool TryTake(ulong length, out ReadOnlyMemory<byte> taken)
    {
        taken = default;
        if (length > (ulong)(bytes.Length - position))
        {
            return false;
        }

        taken = bytes.Slice(position, (int)length);
        position += (int)length;
        return true;
    }
}

