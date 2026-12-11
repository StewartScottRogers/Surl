namespace Surl.Otlp;

/// <summary>A link from a span to another.</summary>
/// <param name="TraceId">The linked trace id, lowercase hex.</param>
/// <param name="SpanId">The linked span id, lowercase hex.</param>
/// <param name="TraceState">The trace state.</param>
/// <param name="Attributes">The attributes.</param>
public sealed record OtlpSpanLink(string TraceId, string SpanId, string TraceState, IReadOnlyList<OtlpAttribute> Attributes);
