namespace Surl.Otlp;

/// <summary>
/// One span with the resource and scope it arrived under (ADR-0212 decision 5). Times are Unix nanoseconds as decimal text
/// because a JSON number loses precision; ids are lowercase hex.
/// </summary>
/// <param name="TraceId">The trace id.</param>
/// <param name="SpanId">The span id.</param>
/// <param name="ParentSpanId">The parent span id, empty for a root.</param>
/// <param name="TraceState">The trace state.</param>
/// <param name="Flags">The span flags.</param>
/// <param name="Name">The name.</param>
/// <param name="Kind">The <c>SpanKind</c> name (<c>unspecified</c>, <c>internal</c>, <c>server</c>, <c>client</c>, <c>producer</c>, <c>consumer</c>).</param>
/// <param name="StartTimeUnixNano">The start time.</param>
/// <param name="EndTimeUnixNano">The end time.</param>
/// <param name="Attributes">The attributes.</param>
/// <param name="DroppedAttributesCount">The dropped-attribute count as sent.</param>
/// <param name="StatusCode">The status code name (<c>unset</c>, <c>ok</c>, <c>error</c>).</param>
/// <param name="StatusMessage">The status message.</param>
/// <param name="Events">The events.</param>
/// <param name="DroppedEventsCount">The dropped-event count as sent.</param>
/// <param name="Links">The links.</param>
/// <param name="DroppedLinksCount">The dropped-link count as sent.</param>
/// <param name="ResourceAttributes">The resource's attributes.</param>
/// <param name="ScopeName">The scope's name.</param>
/// <param name="ScopeVersion">The scope's version.</param>
/// <param name="ScopeAttributes">The scope's attributes.</param>
public sealed record OtlpSpan(
    string TraceId,
    string SpanId,
    string ParentSpanId,
    string TraceState,
    uint Flags,
    string Name,
    string Kind,
    string StartTimeUnixNano,
    string EndTimeUnixNano,
    IReadOnlyList<OtlpAttribute> Attributes,
    uint DroppedAttributesCount,
    string StatusCode,
    string StatusMessage,
    IReadOnlyList<OtlpSpanEvent> Events,
    uint DroppedEventsCount,
    IReadOnlyList<OtlpSpanLink> Links,
    uint DroppedLinksCount,
    IReadOnlyList<OtlpAttribute> ResourceAttributes,
    string ScopeName,
    string ScopeVersion,
    IReadOnlyList<OtlpAttribute> ScopeAttributes);
