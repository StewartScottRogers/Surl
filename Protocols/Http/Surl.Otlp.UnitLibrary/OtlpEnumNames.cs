namespace Surl.Otlp;

/// <summary>The names of the trace enums; a value no name is defined for is a named failure (ADR-0212: enums are strict).</summary>
internal static class OtlpEnumNames
{
    private static readonly string[] SpanKinds = ["unspecified", "internal", "server", "client", "producer", "consumer"];

    private static readonly string[] StatusCodes = ["unset", "ok", "error"];

    public static string SpanKind(ulong value) => Name(SpanKinds, value);

    public static string StatusCode(ulong value) => Name(StatusCodes, value);

    private static string Name(string[] names, ulong value) =>
        value < (ulong)names.Length ? names[value] : throw new OtlpMalformedException(OtlpMalformed.NumberOutOfRange);
}
