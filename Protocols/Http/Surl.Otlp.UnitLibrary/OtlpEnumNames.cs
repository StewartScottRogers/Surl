namespace Surl.Otlp;

/// <summary>The names of the trace enums; a value no name is defined for is a named failure (ADR-0212: enums are strict).</summary>
internal static class OtlpEnumNames
{
    private static readonly string[] SpanKinds = ["unspecified", "internal", "server", "client", "producer", "consumer"];

    private static readonly string[] StatusCodes = ["unset", "ok", "error"];

    private static readonly string[] AggregationTemporalities = ["unspecified", "delta", "cumulative"];

    private const ulong MaximumSeverityNumber = 24;

    public static string SpanKind(ulong value) => Name(SpanKinds, value);

    public static string StatusCode(ulong value) => Name(StatusCodes, value);

    public static string AggregationTemporality(ulong value) => Name(AggregationTemporalities, value);

    /// <summary>A severity number, 0 (unspecified) to 24 (FATAL4).</summary>
    public static uint SeverityNumber(ulong value) =>
        value <= MaximumSeverityNumber ? (uint)value : throw new OtlpMalformedException(OtlpMalformed.NumberOutOfRange);

    private static string Name(string[] names, ulong value) =>
        value < (ulong)names.Length ? names[value] : throw new OtlpMalformedException(OtlpMalformed.NumberOutOfRange);
}
