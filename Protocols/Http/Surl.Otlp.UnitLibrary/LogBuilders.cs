namespace Surl.Otlp;

internal sealed class LogRecordBuilder
{
    public string TimeUnixNano { get; set; } = "0";

    public string ObservedTimeUnixNano { get; set; } = "0";

    public uint SeverityNumber { get; set; }

    public string SeverityText { get; set; } = string.Empty;

    public OtlpValue Body { get; set; } = OtlpValue.None;

    public List<OtlpAttribute> Attributes { get; } = [];

    public uint DroppedAttributesCount { get; set; }

    public uint Flags { get; set; }

    public string TraceId { get; set; } = string.Empty;

    public string SpanId { get; set; } = string.Empty;

    public string EventName { get; set; } = string.Empty;

    public OtlpLogRecord Build(ResourceBuilder resource, ScopeBuilder scope) => new(
        TimeUnixNano,
        ObservedTimeUnixNano,
        SeverityNumber,
        SeverityText,
        Body.Type,
        BodyText(),
        Attributes,
        DroppedAttributesCount,
        Flags,
        TraceId,
        SpanId,
        EventName,
        resource.Attributes,
        scope.Name,
        scope.Version,
        scope.Attributes);

    private string BodyText() => Body.Type switch
    {
        "string" => Body.Text,
        "none" => string.Empty,
        _ => OtlpValueJson.Of(Body),
    };
}

internal sealed class ScopeLogsBuilder
{
    public ScopeBuilder Scope { get; set; } = new();

    public List<LogRecordBuilder> LogRecords { get; } = [];
}

internal sealed class ResourceLogsBuilder
{
    public ResourceBuilder Resource { get; set; } = new();

    public List<ScopeLogsBuilder> ScopeLogs { get; } = [];
}

internal sealed class ExportLogsBuilder
{
    public List<ResourceLogsBuilder> ResourceLogs { get; } = [];

    public IReadOnlyList<OtlpLogRecord> Build() =>
    [
        .. ResourceLogs.SelectMany(resourceLogs => resourceLogs.ScopeLogs.SelectMany(
            scopeLogs => scopeLogs.LogRecords.Select(record => record.Build(resourceLogs.Resource, scopeLogs.Scope)))),
    ];
}
