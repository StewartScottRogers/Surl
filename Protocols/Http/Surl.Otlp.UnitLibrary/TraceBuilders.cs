using System.Globalization;

namespace Surl.Otlp;

internal sealed class StatusBuilder
{
    public string Code { get; set; } = "unset";

    public string Message { get; set; } = string.Empty;
}

internal sealed class EventBuilder
{
    public string Name { get; set; } = string.Empty;

    public string TimeUnixNano { get; set; } = "0";

    public List<OtlpAttribute> Attributes { get; } = [];

    public uint DroppedAttributesCount { get; set; }

    public OtlpSpanEvent Build() => new(Name, TimeUnixNano, Attributes, DroppedAttributesCount);
}

internal sealed class LinkBuilder
{
    public string TraceId { get; set; } = string.Empty;

    public string SpanId { get; set; } = string.Empty;

    public string TraceState { get; set; } = string.Empty;

    public List<OtlpAttribute> Attributes { get; } = [];

    public OtlpSpanLink Build() => new(TraceId, SpanId, TraceState, Attributes);
}

internal sealed class ResourceBuilder
{
    public List<OtlpAttribute> Attributes { get; } = [];
}

internal sealed class ScopeBuilder
{
    public string Name { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public List<OtlpAttribute> Attributes { get; } = [];
}

internal sealed class SpanBuilder
{
    public string TraceId { get; set; } = string.Empty;

    public string SpanId { get; set; } = string.Empty;

    public string ParentSpanId { get; set; } = string.Empty;

    public string TraceState { get; set; } = string.Empty;

    public uint Flags { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = "unspecified";

    public string StartTimeUnixNano { get; set; } = "0";

    public string EndTimeUnixNano { get; set; } = "0";

    public List<OtlpAttribute> Attributes { get; } = [];

    public uint DroppedAttributesCount { get; set; }

    public StatusBuilder Status { get; set; } = new();

    public List<EventBuilder> Events { get; } = [];

    public uint DroppedEventsCount { get; set; }

    public List<LinkBuilder> Links { get; } = [];

    public uint DroppedLinksCount { get; set; }

    public OtlpSpan Build(ResourceBuilder resource, ScopeBuilder scope) => new(
        TraceId,
        SpanId,
        ParentSpanId,
        TraceState,
        Flags,
        Name,
        Kind,
        StartTimeUnixNano,
        EndTimeUnixNano,
        Attributes,
        DroppedAttributesCount,
        Status.Code,
        Status.Message,
        [.. Events.Select(item => item.Build())],
        DroppedEventsCount,
        [.. Links.Select(item => item.Build())],
        DroppedLinksCount,
        resource.Attributes,
        scope.Name,
        scope.Version,
        scope.Attributes);
}

internal sealed class ScopeSpansBuilder
{
    public ScopeBuilder Scope { get; set; } = new();

    public List<SpanBuilder> Spans { get; } = [];
}

internal sealed class ResourceSpansBuilder
{
    public ResourceBuilder Resource { get; set; } = new();

    public List<ScopeSpansBuilder> ScopeSpans { get; } = [];
}

internal sealed class ExportBuilder
{
    public List<ResourceSpansBuilder> ResourceSpans { get; } = [];

    public IReadOnlyList<OtlpSpan> Build() =>
    [
        .. ResourceSpans.SelectMany(resourceSpans => resourceSpans.ScopeSpans.SelectMany(
            scopeSpans => scopeSpans.Spans.Select(span => span.Build(resourceSpans.Resource, scopeSpans.Scope)))),
    ];
}

internal static class NumberText
{
    public static string Of(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    public static string OfDoubleBits(ulong bits) => BitConverter.UInt64BitsToDouble(bits).ToString("R", CultureInfo.InvariantCulture);

    public static string OfSignedBits(ulong bits) => ((long)bits).ToString(CultureInfo.InvariantCulture);

    public static uint ToUInt32(ulong value) =>
        value <= uint.MaxValue ? (uint)value : throw new OtlpMalformedException(OtlpMalformed.NumberOutOfRange);
}
