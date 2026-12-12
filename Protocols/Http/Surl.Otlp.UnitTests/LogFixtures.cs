using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

/// <summary>
/// One logs export with one resource, one scope and three log records (a string body, a key-value list body, no body), written
/// twice: as protobuf bytes from the field numbers of opentelemetry-proto's logs.proto, and as OTLP JSON.
/// </summary>
internal static class LogFixtures
{
    public static byte[] Protobuf()
    {
        // Record 1: time_unix_nano(1)=1000 fixed64, severity_number(2)=9 INFO, severity_text(3)="INFO", body(5) { string_value(1) },
        // attributes(6) http.method="GET", dropped_attributes_count(7)=2, flags(8)=1 fixed32, trace_id(9), span_id(10),
        // observed_time_unix_nano(11)=1001 fixed64, event_name(12)="greeting".
        var first = MetricFixtures.Join(
            Fixed64Field(1, 1000),
            VarintField(2, 9),
            StringField(3, "INFO"),
            LenField(5, StringField(1, "hello")),
            TraceFixtures.StringAttribute(6, "http.method", "GET"),
            VarintField(7, 2),
            Fixed32Field(8, 1),
            LenField(9, TraceFixtures.TraceId),
            LenField(10, TraceFixtures.SpanA),
            Fixed64Field(11, 1001),
            StringField(12, "greeting"));

        // Record 2: severity_number(2)=17 ERROR, body(5) { kvlist_value(6) { values(1) a = int_value(3) 1,
        //   b = array_value(5) { values(1) bool_value(2) true, double_value(4) 0.5, bytes_value(7) 01 02 03, an AnyValue with nothing set } } }.
        var second = MetricFixtures.Join(
            VarintField(2, 17),
            LenField(
                5,
                LenField(
                    6,
                    LenField(1, StringField(1, "a"), LenField(2, VarintField(3, 1))),
                    LenField(
                        1,
                        StringField(1, "b"),
                        LenField(
                            2,
                            LenField(
                                5,
                                LenField(1, VarintField(2, 1)),
                                LenField(1, DoubleField(4, 0.5)),
                                LenField(1, LenField(7, [1, 2, 3])),
                                LenField(1)))))));

        // Record 3: nothing set but an unknown field (99, varint), which is skipped.
        var third = VarintField(99, 7);

        // ExportLogsServiceRequest.resource_logs(1) { resource(1) { attributes(1) service.name }, scope_logs(2) {
        //   scope(1) { name(1), version(2), attributes(3) }, log_records(2) x3 } }
        return LenField(
            1,
            LenField(1, TraceFixtures.StringAttribute(1, "service.name", "curl-test")),
            LenField(
                2,
                LenField(1, StringField(1, "scope-a"), StringField(2, "1.0"), TraceFixtures.StringAttribute(3, "scope.key", "scope.value")),
                LenField(2, first),
                LenField(2, second),
                LenField(2, third)));
    }

    public const string Json = """
        {
          "resourceLogs": [{
            "resource": { "attributes": [{ "key": "service.name", "value": { "stringValue": "curl-test" } }] },
            "scopeLogs": [{
              "scope": { "name": "scope-a", "version": "1.0",
                         "attributes": [{ "key": "scope.key", "value": { "stringValue": "scope.value" } }] },
              "logRecords": [
                {
                  "timeUnixNano": "1000", "observedTimeUnixNano": 1001, "severityNumber": 9, "severityText": "INFO",
                  "body": { "stringValue": "hello" },
                  "attributes": [{ "key": "http.method", "value": { "stringValue": "GET" } }],
                  "droppedAttributesCount": 2, "flags": 1,
                  "traceId": "0102030405060708090A0B0C0D0E0F10", "spanId": "a1a2a3a4a5a6a7a8",
                  "eventName": "greeting"
                },
                {
                  "severityNumber": 17,
                  "body": { "kvlistValue": { "values": [
                    { "key": "a", "value": { "intValue": "1" } },
                    { "key": "b", "value": { "arrayValue": { "values": [
                      { "boolValue": true }, { "doubleValue": 0.5 }, { "bytesValue": "AQID" }, {} ] } } }
                  ] } }
                },
                { "someFutureField": 7 }
              ]
            }]
          }]
        }
        """;

    public static string Dump(OtlpLogRecord record) => string.Join(
        '|',
        record.TimeUnixNano,
        record.ObservedTimeUnixNano,
        record.SeverityNumber,
        record.SeverityText,
        record.BodyType,
        record.Body,
        TraceFixtures.DumpAttributes(record.Attributes),
        record.DroppedAttributesCount,
        record.Flags,
        record.TraceId,
        record.SpanId,
        record.EventName,
        TraceFixtures.DumpAttributes(record.ResourceAttributes),
        record.ScopeName,
        record.ScopeVersion,
        TraceFixtures.DumpAttributes(record.ScopeAttributes));
}
