using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

/// <summary>
/// One export with one resource, one scope and two spans (B is A's child), written twice: as protobuf bytes from the field
/// numbers of opentelemetry-proto, and as OTLP JSON. Both must decode to the same records.
/// </summary>
internal static class TraceFixtures
{
    public const string TraceIdHex = "0102030405060708090a0b0c0d0e0f10";
    public const string SpanAHex = "a1a2a3a4a5a6a7a8";
    public const string SpanBHex = "b1b2b3b4b5b6b7b8";
    public const string LinkTraceHex = "11111111111111111111111111111111";
    public const string LinkSpanHex = "2222222222222222";

    public static byte[] TraceId => Convert.FromHexString(TraceIdHex);

    public static byte[] SpanA => Convert.FromHexString(SpanAHex);

    public static byte[] SpanB => Convert.FromHexString(SpanBHex);

    public static byte[] StringAttribute(int field, string key, string value) =>
        LenField(field, StringField(1, key), LenField(2, StringField(1, value)));

    public static byte[] Protobuf()
    {
        // Span A, a root: trace_id(1), span_id(2), trace_state(3), name(5), kind(6)=3 CLIENT, start(7), end(8),
        // attributes(9) http.request.method="GET" and http.response.status_code=200 (int_value 3), dropped_attributes_count(10)=2,
        // events(11), dropped_events_count(12)=1, links(13), dropped_links_count(14)=3, status(15) {message(2), code(3)=2 ERROR}, flags(16)=1.
        var spanA = new[]
        {
            LenField(1, TraceId),
            LenField(2, SpanA),
            StringField(3, "k=v"),
            StringField(5, "GET /"),
            VarintField(6, 3),
            Fixed64Field(7, 1700000000000000000),
            Fixed64Field(8, 1700000000500000000),
            StringAttribute(9, "http.request.method", "GET"),
            LenField(9, StringField(1, "http.response.status_code"), LenField(2, VarintField(3, 200))),
            VarintField(10, 2),
            // Event: time_unix_nano(1) fixed64, name(2), attributes(3) cached=true (bool_value 2), dropped_attributes_count(4)=4.
            LenField(11, Fixed64Field(1, 1700000000100000000), StringField(2, "dns"), LenField(3, StringField(1, "cached"), LenField(2, VarintField(2, 1))), VarintField(4, 4)),
            VarintField(12, 1),
            // Link: trace_id(1), span_id(2), trace_state(3), attributes(4) rel="follows".
            LenField(13, LenField(1, Repeat(0x11, 16)), LenField(2, Repeat(0x22, 8)), StringField(3, "x=y"), StringAttribute(4, "rel", "follows")),
            VarintField(14, 3),
            LenField(15, StringField(2, "boom"), VarintField(3, 2)),
            Fixed32Field(16, 1),
            // A field this reader does not know (99, varint) must be skipped.
            VarintField(99, 7),
        };

        // Span B, A's child: parent_span_id(4)=A, kind(6)=1 INTERNAL, attributes ratio=0.5 (double_value 4, 0x3FE0000000000000),
        // blob=01 02 03 (bytes_value 7), arr=["a", 7] (array_value 5 of values(1)), map={inner:"x"} (kvlist_value 6 of values(1)).
        var spanB = new[]
        {
            LenField(1, TraceId),
            LenField(2, SpanB),
            LenField(4, SpanA),
            StringField(5, "dns lookup"),
            VarintField(6, 1),
            Fixed64Field(7, 1700000000200000000),
            Fixed64Field(8, 1700000000300000000),
            LenField(9, StringField(1, "ratio"), LenField(2, Fixed64Field(4, 0x3FE0000000000000))),
            LenField(9, StringField(1, "blob"), LenField(2, LenField(7, [1, 2, 3]))),
            LenField(9, StringField(1, "arr"), LenField(2, LenField(5, LenField(1, StringField(1, "a")), LenField(1, VarintField(3, 7))))),
            LenField(9, StringField(1, "map"), LenField(2, LenField(6, LenField(1, StringField(1, "inner"), LenField(2, StringField(1, "x")))))),
            LenField(9, StringField(1, "empty"), LenField(2)),
        };

        // ExportTraceServiceRequest.resource_spans(1) { resource(1) { attributes(1) service.name }, scope_spans(2) {
        //   scope(1) { name(1), version(2), attributes(3) }, spans(2) x2 } }
        return LenField(
            1,
            LenField(1, StringAttribute(1, "service.name", "curl-test")),
            LenField(
                2,
                LenField(1, StringField(1, "scope-a"), StringField(2, "1.0"), StringAttribute(3, "scope.key", "scope.value")),
                LenField(2, [.. spanA.SelectMany(part => part)]),
                LenField(2, [.. spanB.SelectMany(part => part)])));
    }

    public const string Json = """
        {
          "resourceSpans": [{
            "resource": { "attributes": [{ "key": "service.name", "value": { "stringValue": "curl-test" } }] },
            "scopeSpans": [{
              "scope": { "name": "scope-a", "version": "1.0",
                         "attributes": [{ "key": "scope.key", "value": { "stringValue": "scope.value" } }] },
              "spans": [
                {
                  "traceId": "0102030405060708090A0B0C0D0E0F10",
                  "spanId": "a1a2a3a4a5a6a7a8",
                  "traceState": "k=v",
                  "parentSpanId": "",
                  "name": "GET /",
                  "kind": 3,
                  "startTimeUnixNano": "1700000000000000000",
                  "endTimeUnixNano": 1700000000500000000,
                  "attributes": [
                    { "key": "http.request.method", "value": { "stringValue": "GET" } },
                    { "key": "http.response.status_code", "value": { "intValue": "200" } }
                  ],
                  "droppedAttributesCount": 2,
                  "events": [{
                    "timeUnixNano": "1700000000100000000", "name": "dns",
                    "attributes": [{ "key": "cached", "value": { "boolValue": true } }],
                    "droppedAttributesCount": 4
                  }],
                  "droppedEventsCount": 1,
                  "links": [{
                    "traceId": "11111111111111111111111111111111", "spanId": "2222222222222222", "traceState": "x=y",
                    "attributes": [{ "key": "rel", "value": { "stringValue": "follows" } }]
                  }],
                  "droppedLinksCount": 3,
                  "status": { "message": "boom", "code": 2 },
                  "flags": 1,
                  "someFutureField": { "ignored": true }
                },
                {
                  "traceId": "0102030405060708090a0b0c0d0e0f10",
                  "spanId": "b1b2b3b4b5b6b7b8",
                  "parentSpanId": "a1a2a3a4a5a6a7a8",
                  "name": "dns lookup",
                  "kind": 1,
                  "startTimeUnixNano": "1700000000200000000",
                  "endTimeUnixNano": "1700000000300000000",
                  "attributes": [
                    { "key": "ratio", "value": { "doubleValue": 0.5 } },
                    { "key": "blob", "value": { "bytesValue": "AQID" } },
                    { "key": "arr", "value": { "arrayValue": { "values": [{ "stringValue": "a" }, { "intValue": 7 }] } } },
                    { "key": "map", "value": { "kvlistValue": { "values": [{ "key": "inner", "value": { "stringValue": "x" } }] } } },
                    { "key": "empty", "value": {} }
                  ]
                }
              ]
            }]
          }]
        }
        """;

    /// <summary>Everything a span carries, as one string, so two decodings are compared field for field.</summary>
    public static string Dump(OtlpSpan span) => string.Join(
        '|',
        span.TraceId,
        span.SpanId,
        span.ParentSpanId,
        span.TraceState,
        span.Flags,
        span.Name,
        span.Kind,
        span.StartTimeUnixNano,
        span.EndTimeUnixNano,
        DumpAttributes(span.Attributes),
        span.DroppedAttributesCount,
        span.StatusCode,
        span.StatusMessage,
        string.Join(';', span.Events.Select(item => $"{item.Name}@{item.TimeUnixNano}[{DumpAttributes(item.Attributes)}]{item.DroppedAttributesCount}")),
        span.DroppedEventsCount,
        string.Join(';', span.Links.Select(item => $"{item.TraceId}/{item.SpanId}/{item.TraceState}[{DumpAttributes(item.Attributes)}]")),
        span.DroppedLinksCount,
        DumpAttributes(span.ResourceAttributes),
        span.ScopeName,
        span.ScopeVersion,
        DumpAttributes(span.ScopeAttributes));

    public static string DumpAttributes(IReadOnlyList<OtlpAttribute> attributes) =>
        string.Join(',', attributes.Select(item => $"{item.Key}={DumpValue(item.Value)}"));

    public static string DumpValue(OtlpValue value) =>
        $"{value.Type}:{value.Text}({string.Join(',', value.Items.Select(DumpValue))})<{DumpAttributes(value.Pairs)}>";
}
