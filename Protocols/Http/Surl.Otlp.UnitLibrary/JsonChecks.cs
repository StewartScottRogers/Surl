using System.Text.Json;

namespace Surl.Otlp;

/// <summary>Setters for members that are read for correctness and then dropped: the JSON kind and the value's range are checked, nothing is kept.</summary>
internal static class JsonChecks
{
    public static void UInt64<T>(T _, JsonElement value) => JsonValues.ReadUInt64(value);

    public static void UInt32<T>(T _, JsonElement value) => JsonValues.ReadUInt32(value);

    public static void Int64<T>(T _, JsonElement value) => JsonValues.ReadInt64Text(value);

    public static void Double<T>(T _, JsonElement value) => JsonValues.ReadDoubleText(value);
}
