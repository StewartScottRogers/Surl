namespace Surl.Otlp;

/// <summary>Setters for fields that are read for correctness and then dropped: the wire type and the value's range are checked, nothing is kept.</summary>
internal static class ProtobufChecks
{
    public static void Varint<T>(T _, ProtobufField field) => field.ReadVarint();

    public static void Fixed64<T>(T _, ProtobufField field) => field.ReadFixed64();

    public static void PackedVarints<T>(T _, ProtobufField field) => Require(field.ReadRepeatedVarints([]));

    public static List<ulong> ReadFixed64s(ProtobufField field)
    {
        var values = new List<ulong>();
        Require(field.ReadRepeatedFixed64(values));
        return values;
    }

    private static void Require(OtlpMalformed failure)
    {
        if (failure != OtlpMalformed.None)
        {
            throw new OtlpMalformedException(failure);
        }
    }
}
