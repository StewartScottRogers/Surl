namespace Surl.Otlp;

/// <summary>One log record with the resource and scope it arrived under (ADR-0212 decision 5). Times are Unix nanoseconds as decimal text; ids are lowercase hex.</summary>
/// <param name="TimeUnixNano">The time, <c>0</c> when not sent.</param>
/// <param name="ObservedTimeUnixNano">The observed time, <c>0</c> when not sent.</param>
/// <param name="SeverityNumber">The severity number, 0 to 24.</param>
/// <param name="SeverityText">The severity text.</param>
/// <param name="BodyType">The body's <see cref="OtlpValue.Type" />, <c>none</c> when there is no body.</param>
/// <param name="Body">A string body as itself, no body as empty text, any other value as its OTLP JSON text.</param>
/// <param name="Attributes">The attributes.</param>
/// <param name="DroppedAttributesCount">The dropped-attribute count as sent.</param>
/// <param name="Flags">The flags.</param>
/// <param name="TraceId">The trace id, empty when not sent.</param>
/// <param name="SpanId">The span id, empty when not sent.</param>
/// <param name="EventName">The event name.</param>
/// <param name="ResourceAttributes">The resource's attributes.</param>
/// <param name="ScopeName">The scope's name.</param>
/// <param name="ScopeVersion">The scope's version.</param>
/// <param name="ScopeAttributes">The scope's attributes.</param>
public sealed record OtlpLogRecord(
    string TimeUnixNano,
    string ObservedTimeUnixNano,
    uint SeverityNumber,
    string SeverityText,
    string BodyType,
    string Body,
    IReadOnlyList<OtlpAttribute> Attributes,
    uint DroppedAttributesCount,
    uint Flags,
    string TraceId,
    string SpanId,
    string EventName,
    IReadOnlyList<OtlpAttribute> ResourceAttributes,
    string ScopeName,
    string ScopeVersion,
    IReadOnlyList<OtlpAttribute> ScopeAttributes);
