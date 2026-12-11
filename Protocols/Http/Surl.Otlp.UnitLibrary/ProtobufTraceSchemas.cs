namespace Surl.Otlp;

/// <summary>
/// The trace messages as field-number tables, from opentelemetry-proto: <c>trace_service.proto</c> (request 1 = resource_spans),
/// <c>trace.proto</c> (ResourceSpans, ScopeSpans, Span, Event, Link, Status), <c>resource.proto</c> and <c>common.proto</c>.
/// </summary>
internal static class ProtobufTraceSchemas
{
    private static readonly ProtobufSchema<StatusBuilder> Status = new(new()
    {
        [2] = (target, field) => target.Message = field.ReadString(),
        [3] = (target, field) => target.Code = OtlpEnumNames.StatusCode(field.ReadVarint()),
    });

    private static readonly ProtobufSchema<EventBuilder> Event = new(new()
    {
        [1] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [2] = (target, field) => target.Name = field.ReadString(),
        [3] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [4] = (target, field) => target.DroppedAttributesCount = NumberText.ToUInt32(field.ReadVarint()),
    });

    private static readonly ProtobufSchema<LinkBuilder> Link = new(new()
    {
        [1] = (target, field) => target.TraceId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.TraceIdBytes, false),
        [2] = (target, field) => target.SpanId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.SpanIdBytes, false),
        [3] = (target, field) => target.TraceState = field.ReadString(),
        [4] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
    });

    private static readonly ProtobufSchema<SpanBuilder> Span = new(new()
    {
        [1] = (target, field) => target.TraceId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.TraceIdBytes, false),
        [2] = (target, field) => target.SpanId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.SpanIdBytes, false),
        [3] = (target, field) => target.TraceState = field.ReadString(),
        [4] = (target, field) => target.ParentSpanId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.SpanIdBytes, true),
        [5] = (target, field) => target.Name = field.ReadString(),
        [6] = (target, field) => target.Kind = OtlpEnumNames.SpanKind(field.ReadVarint()),
        [7] = (target, field) => target.StartTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [8] = (target, field) => target.EndTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [9] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [10] = (target, field) => target.DroppedAttributesCount = NumberText.ToUInt32(field.ReadVarint()),
        [11] = (target, field) => target.Events.Add(Event.Read(field.ReadBytes())),
        [12] = (target, field) => target.DroppedEventsCount = NumberText.ToUInt32(field.ReadVarint()),
        [13] = (target, field) => target.Links.Add(Link.Read(field.ReadBytes())),
        [14] = (target, field) => target.DroppedLinksCount = NumberText.ToUInt32(field.ReadVarint()),
        [15] = (target, field) => target.Status = Status.Read(field.ReadBytes()),
        [16] = (target, field) => target.Flags = field.ReadFixed32(),
    });

    private static readonly ProtobufSchema<ResourceBuilder> Resource = new(new()
    {
        [1] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
    });

    private static readonly ProtobufSchema<ScopeBuilder> Scope = new(new()
    {
        [1] = (target, field) => target.Name = field.ReadString(),
        [2] = (target, field) => target.Version = field.ReadString(),
        [3] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
    });

    private static readonly ProtobufSchema<ScopeSpansBuilder> ScopeSpans = new(new()
    {
        [1] = (target, field) => target.Scope = Scope.Read(field.ReadBytes()),
        [2] = (target, field) => target.Spans.Add(Span.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<ResourceSpansBuilder> ResourceSpans = new(new()
    {
        [1] = (target, field) => target.Resource = Resource.Read(field.ReadBytes()),
        [2] = (target, field) => target.ScopeSpans.Add(ScopeSpans.Read(field.ReadBytes())),
    });

    /// <summary>The <c>ExportTraceServiceRequest</c>.</summary>
    public static readonly ProtobufSchema<ExportBuilder> Export = new(new()
    {
        [1] = (target, field) => target.ResourceSpans.Add(ResourceSpans.Read(field.ReadBytes())),
    });
}
