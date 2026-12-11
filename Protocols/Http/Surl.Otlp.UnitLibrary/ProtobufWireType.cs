namespace Surl.Otlp;

/// <summary>The wire types the reader accepts (groups, 3 and 4, are refused).</summary>
internal enum ProtobufWireType
{
    Varint = 0,
    Fixed64 = 1,
    LengthDelimited = 2,
    Fixed32 = 5,
}
