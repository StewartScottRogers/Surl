namespace Surl.Otlp;

/// <summary>The logs messages as camelCase member tables (OTLP's JSON mapping; snake_case names are read as camelCase).</summary>
internal static class JsonLogSchemas
{
    private static readonly JsonSchema<LogRecordBuilder> LogRecord = new(new()
    {
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["observedTimeUnixNano"] = (target, value) => target.ObservedTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["severityNumber"] = (target, value) => target.SeverityNumber = OtlpEnumNames.SeverityNumber(JsonValues.ReadEnum(value)),
        ["severityText"] = (target, value) => target.SeverityText = JsonValues.ReadString(value),
        ["body"] = (target, value) => target.Body = JsonAnyValues.ReadAnyValue(value, 1),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["droppedAttributesCount"] = (target, value) => target.DroppedAttributesCount = JsonValues.ReadUInt32(value),
        ["flags"] = (target, value) => target.Flags = JsonValues.ReadUInt32(value),
        ["traceId"] = (target, value) => target.TraceId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.TraceIdBytes, true),
        ["spanId"] = (target, value) => target.SpanId = OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.SpanIdBytes, true),
        ["eventName"] = (target, value) => target.EventName = JsonValues.ReadString(value),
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

    private static readonly JsonSchema<ScopeLogsBuilder> ScopeLogs = new(new()
    {
        ["scope"] = (target, value) => target.Scope = Scope.Read(value),
        ["logRecords"] = (target, value) => LogRecord.ReadEach(value, target.LogRecords),
    });

    private static readonly JsonSchema<ResourceLogsBuilder> ResourceLogs = new(new()
    {
        ["resource"] = (target, value) => target.Resource = Resource.Read(value),
        ["scopeLogs"] = (target, value) => ScopeLogs.ReadEach(value, target.ScopeLogs),
    });

    /// <summary>The <c>ExportLogsServiceRequest</c>.</summary>
    public static readonly JsonSchema<ExportLogsBuilder> Export = new(new()
    {
        ["resourceLogs"] = (target, value) => ResourceLogs.ReadEach(value, target.ResourceLogs),
    });
}
