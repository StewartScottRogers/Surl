namespace Surl.Otlp;

/// <summary>The outcome of decoding a trace export: its spans, or the named reason it is malformed.</summary>
/// <param name="Spans">The spans in the order sent; empty when malformed.</param>
/// <param name="Malformed">Why the export is malformed, <see cref="OtlpMalformed.None" /> when it decoded.</param>
public sealed record OtlpTraceDecodeResult(IReadOnlyList<OtlpSpan> Spans, OtlpMalformed Malformed)
{
    /// <summary>Whether the export decoded.</summary>
    public bool IsSuccess => Malformed == OtlpMalformed.None;
}
