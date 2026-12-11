namespace Surl.Otlp;

/// <summary>The trace messages as camelCase member tables (OTLP's JSON mapping; snake_case names are read as camelCase).</summary>
internal static class JsonTraceSchemas
{
    private static readonly JsonSchema<StatusBuilder> Status = new(new()
    {
        ["message"] = (target, value) => target.Message = JsonValues.ReadString(value),
        ["code"] = (target, value) => target.Code = OtlpEnumNames.StatusCode(JsonValues.ReadEnum(value)),
    });

    private static readonly JsonSchema<EventBuilder> Event = new(new()
    {
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["name"] = (target, value) => target.Name = JsonValues.ReadString(value),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["droppedAttributesCount"] = (target, value) => target.DroppedAttributesCount = JsonValues.ReadUInt32(value),
    });

    private static readonly JsonSchema<LinkBuilder> Link = new(new()
    {
        ["traceId"] = (target, value) => target.TraceId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.TraceIdBytes, false),
        ["spanId"] = (target, value) => target.SpanId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.SpanIdBytes, false),
        ["traceState"] = (target, value) => target.TraceState = JsonValues.ReadString(value),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
    });

    private static readonly JsonSchema<SpanBuilder> Span = new(new()
    {
        ["traceId"] = (target, value) => target.TraceId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.TraceIdBytes, false),
        ["spanId"] = (target, value) => target.SpanId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.SpanIdBytes, false),
        ["traceState"] = (target, value) => target.TraceState = JsonValues.ReadString(value),
        ["parentSpanId"] = (target, value) => target.ParentSpanId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.SpanIdBytes, true),
        ["name"] = (target, value) => target.Name = JsonValues.ReadString(value),
        ["kind"] = (target, value) => target.Kind = OtlpEnumNames.SpanKind(JsonValues.ReadEnum(value)),
        ["startTimeUnixNano"] = (target, value) => target.StartTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["endTimeUnixNano"] = (target, value) => target.EndTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["droppedAttributesCount"] = (target, value) => target.DroppedAttributesCount = JsonValues.ReadUInt32(value),
        ["events"] = (target, value) => Event.ReadEach(value, target.Events),
        ["droppedEventsCount"] = (target, value) => target.DroppedEventsCount = JsonValues.ReadUInt32(value),
        ["links"] = (target, value) => Link.ReadEach(value, target.Links),
        ["droppedLinksCount"] = (target, value) => target.DroppedLinksCount = JsonValues.ReadUInt32(value),
        ["status"] = (target, value) => target.Status = Status.Read(value),
        ["flags"] = (target, value) => target.Flags = JsonValues.ReadUInt32(value),
    });

    private static readonly JsonSchema<ResourceBuilder> Resource = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
    });

    private static readonly JsonSchema<ScopeBuilder> Scope = new(new()
    {
        ["name"] = (target, value) => target.Name = JsonValues.ReadString(value),
        ["version"] = (target, value) => target.Version = JsonValues.ReadString(value),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
    });

    private static readonly JsonSchema<ScopeSpansBuilder> ScopeSpans = new(new()
    {
        ["scope"] = (target, value) => target.Scope = Scope.Read(value),
        ["spans"] = (target, value) => Span.ReadEach(value, target.Spans),
    });

    private static readonly JsonSchema<ResourceSpansBuilder> ResourceSpans = new(new()
    {
        ["resource"] = (target, value) => target.Resource = Resource.Read(value),
        ["scopeSpans"] = (target, value) => ScopeSpans.ReadEach(value, target.ScopeSpans),
    });

    /// <summary>The <c>ExportTraceServiceRequest</c>.</summary>
    public static readonly JsonSchema<ExportBuilder> Export = new(new()
    {
        ["resourceSpans"] = (target, value) => ResourceSpans.ReadEach(value, target.ResourceSpans),
    });

}

