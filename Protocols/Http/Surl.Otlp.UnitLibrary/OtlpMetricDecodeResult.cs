namespace Surl.Otlp;

/// <summary>The outcome of decoding a metrics export: its metrics, or the named reason it is malformed.</summary>
/// <param name="Metrics">The metrics in the order sent; empty when malformed.</param>
/// <param name="Malformed">Why the export is malformed, <see cref="OtlpMalformed.None" /> when it decoded.</param>
public sealed record OtlpMetricDecodeResult(IReadOnlyList<OtlpMetric> Metrics, OtlpMalformed Malformed)
{
    /// <summary>Whether the export decoded.</summary>
    public bool IsSuccess => Malformed == OtlpMalformed.None;
}
