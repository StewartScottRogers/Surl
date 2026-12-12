namespace Surl.Otlp;

/// <summary>
/// The logs messages as field-number tables, from opentelemetry-proto: <c>logs_service.proto</c> (request 1 = resource_logs),
/// <c>logs.proto</c> (ResourceLogs, ScopeLogs, LogRecord), <c>resource.proto</c> and <c>common.proto</c>.
/// </summary>
internal static class ProtobufLogSchemas
{
    private static readonly ProtobufSchema<LogRecordBuilder> LogRecord = new(new()
    {
        [1] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [2] = (target, field) => target.SeverityNumber = OtlpEnumNames.SeverityNumber(field.ReadVarint()),
        [3] = (target, field) => target.SeverityText = field.ReadString(),
        [5] = (target, field) => target.Body = ProtobufValues.ReadAnyValue(field.ReadBytes(), 1),
        [6] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [7] = (target, field) => target.DroppedAttributesCount = NumberText.ToUInt32(field.ReadVarint()),
        [8] = (target, field) => target.Flags = field.ReadFixed32(),
        [9] = (target, field) => target.TraceId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.TraceIdBytes, true),
        [10] = (target, field) => target.SpanId = OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.SpanIdBytes, true),
        [11] = (target, field) => target.ObservedTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [12] = (target, field) => target.EventName = field.ReadString(),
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

    private static readonly ProtobufSchema<ScopeLogsBuilder> ScopeLogs = new(new()
    {
        [1] = (target, field) => target.Scope = Scope.Read(field.ReadBytes()),
        [2] = (target, field) => target.LogRecords.Add(LogRecord.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<ResourceLogsBuilder> ResourceLogs = new(new()
    {
        [1] = (target, field) => target.Resource = Resource.Read(field.ReadBytes()),
        [2] = (target, field) => target.ScopeLogs.Add(ScopeLogs.Read(field.ReadBytes())),
    });

    /// <summary>The <c>ExportLogsServiceRequest</c>.</summary>
    public static readonly ProtobufSchema<ExportLogsBuilder> Export = new(new()
    {
        [1] = (target, field) => target.ResourceLogs.Add(ResourceLogs.Read(field.ReadBytes())),
    });
}
