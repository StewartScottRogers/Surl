using System.Text;

namespace Surl.Otlp;

/// <summary>One field read from a message. The typed accessors refuse the wrong wire type.</summary>
internal readonly struct ProtobufField(int fieldNumber, ProtobufWireType wireType, ulong value, ReadOnlyMemory<byte> content)
{
    public int FieldNumber { get; } = fieldNumber;

    public ProtobufWireType WireType { get; } = wireType;

    private ulong Value { get; } = value;

    private ReadOnlyMemory<byte> Content { get; } = content;

    public ulong ReadVarint() => Require(ProtobufWireType.Varint).Value;

    public ulong ReadFixed64() => Require(ProtobufWireType.Fixed64).Value;

    public uint ReadFixed32() => (uint)Require(ProtobufWireType.Fixed32).Value;

    public ReadOnlyMemory<byte> ReadBytes() => Require(ProtobufWireType.LengthDelimited).Content;

    public string ReadString() => Encoding.UTF8.GetString(ReadBytes().Span);

    /// <summary>Appends a repeated varint field, packed (one length-delimited run) or unpacked (one field per value).</summary>
    public OtlpMalformed ReadRepeatedVarints(List<ulong> into)
    {
        if (WireType == ProtobufWireType.Varint)
        {
            into.Add(Value);
            return OtlpMalformed.None;
        }

        if (WireType != ProtobufWireType.LengthDelimited)
        {
            return OtlpMalformed.WrongWireType;
        }

        var packed = new ProtobufReader(Content);
        while (!packed.IsAtEnd)
        {
            var failure = packed.TryReadVarint(out var next);
            if (failure != OtlpMalformed.None)
            {
                return failure;
            }

            into.Add(next);
        }

        return OtlpMalformed.None;
    }

    /// <summary>Appends a repeated fixed64 field, packed or unpacked.</summary>
    public OtlpMalformed ReadRepeatedFixed64(List<ulong> into)
    {
        if (WireType == ProtobufWireType.Fixed64)
        {
            into.Add(Value);
            return OtlpMalformed.None;
        }

        if (WireType != ProtobufWireType.LengthDelimited)
        {
            return OtlpMalformed.WrongWireType;
        }

        if (Content.Length % 8 != 0)
        {
            return OtlpMalformed.TruncatedField;
        }

        for (var offset = 0; offset < Content.Length; offset += 8)
        {
            into.Add(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(Content.Span[offset..]));
        }

        return OtlpMalformed.None;
    }

    private ProtobufField Require(ProtobufWireType expected) =>
        WireType == expected ? this : throw new OtlpMalformedException(OtlpMalformed.WrongWireType);
}
