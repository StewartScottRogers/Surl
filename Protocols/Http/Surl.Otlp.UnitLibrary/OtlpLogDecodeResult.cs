namespace Surl.Otlp;

/// <summary>The outcome of decoding a logs export: its log records, or the named reason it is malformed.</summary>
/// <param name="Logs">The log records in the order sent; empty when malformed.</param>
/// <param name="Malformed">Why the export is malformed, <see cref="OtlpMalformed.None" /> when it decoded.</param>
public sealed record OtlpLogDecodeResult(IReadOnlyList<OtlpLogRecord> Logs, OtlpMalformed Malformed)
{
    /// <summary>Whether the export decoded.</summary>
    public bool IsSuccess => Malformed == OtlpMalformed.None;
}
