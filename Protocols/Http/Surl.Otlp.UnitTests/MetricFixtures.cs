using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

/// <summary>
/// One metrics export with one resource, one scope and six metrics (gauge, sum, histogram, exponential histogram, summary and
/// one with no data), written twice: as protobuf bytes from the field numbers of opentelemetry-proto's metrics.proto, and as
/// OTLP JSON. Both must decode to the same records.
/// </summary>
internal static class MetricFixtures
{
    public const string ExemplarTraceHex = "0102030405060708090a0b0c0d0e0f10";
    public const string ExemplarSpanHex = "a1a2a3a4a5a6a7a8";

    public static byte[] Exemplar() => Join(
        // Exemplar: time_unix_nano(2) fixed64, as_double(3), span_id(4) 8 bytes, trace_id(5) 16 bytes, as_int(6) sfixed64,
        // filtered_attributes(7) k="v".
        Fixed64Field(2, 300),
        DoubleField(3, 1.5),
        LenField(4, Convert.FromHexString(ExemplarSpanHex)),
        LenField(5, Convert.FromHexString(ExemplarTraceHex)),
        Fixed64Field(6, 9),
        TraceFixtures.StringAttribute(7, "k", "v"));

    public static byte[] Protobuf()
    {
        // Metric 1, a gauge: name(1), description(2), unit(3), gauge(5) { data_points(1) x2 }.
        // Point one: attributes(7) room="kitchen", start_time_unix_nano(2)=100, time_unix_nano(3)=200, as_int(6)=21 (sfixed64),
        // exemplars(5), flags(8)=1. Point two: time(3)=250, as_double(4)=21.5.
        var gauge = Join(
            StringField(1, "temp"),
            StringField(2, "room temperature"),
            StringField(3, "Cel"),
            LenField(
                5,
                LenField(1, TraceFixtures.StringAttribute(7, "room", "kitchen"), Fixed64Field(2, 100), Fixed64Field(3, 200), Fixed64Field(6, 21), LenField(5, Exemplar()), VarintField(8, 1)),
                LenField(1, Fixed64Field(3, 250), DoubleField(4, 21.5))));

        // Metric 2, a sum: sum(7) { data_points(1) x2, aggregation_temporality(2)=2 CUMULATIVE, is_monotonic(3)=true }.
        // Point two is as_int(6) = -5 as two's complement (0xFFFFFFFFFFFFFFFB).
        var sum = Join(
            StringField(1, "requests"),
            LenField(
                7,
                LenField(1, Fixed64Field(3, 300), Fixed64Field(6, 42)),
                LenField(1, Fixed64Field(6, 0xFFFFFFFFFFFFFFFB)),
                VarintField(2, 2),
                VarintField(3, 1)));

        // Metric 3, a histogram: histogram(9) { data_points(1), aggregation_temporality(2)=1 DELTA }.
        // Point: attributes(9) route="/", start(2), time(3), count(4)=4, sum(5)=10.5, bucket_counts(6) packed fixed64 [1,2,1],
        // explicit_bounds(7) packed double [5.0, 10.0], exemplars(8), flags(10)=1, min(11)=0.5, max(12)=9.0.
        var histogram = Join(
            StringField(1, "latency"),
            LenField(
                9,
                LenField(
                    1,
                    TraceFixtures.StringAttribute(9, "route", "/"),
                    Fixed64Field(2, 100),
                    Fixed64Field(3, 400),
                    Fixed64Field(4, 4),
                    DoubleField(5, 10.5),
                    LenField(6, Raw64(1), Raw64(2), Raw64(1)),
                    LenField(7, RawDouble(5.0), RawDouble(10.0)),
                    LenField(8, Exemplar()),
                    VarintField(10, 1),
                    DoubleField(11, 0.5),
                    DoubleField(12, 9.0)),
                VarintField(2, 1)));

        // Metric 4, an exponential histogram: exponential_histogram(10) { data_points(1), aggregation_temporality(2)=2 }.
        // Point: attributes(1) host="a", start(2), time(3), count(4)=3, sum(5)=6.0, scale(6)=2 (sint32, zigzag 4),
        // zero_count(7)=1, positive(8) { offset(1)=1 (zigzag 2), bucket_counts(2) packed varint [1,1] },
        // negative(9) { offset(1)=-1 (zigzag 1), bucket_counts(2) [0] }, flags(10)=1, exemplars(11), min(12)=1.0, max(13)=3.0,
        // zero_threshold(14)=0.1.
        var exponentialHistogram = Join(
            StringField(1, "size"),
            LenField(
                10,
                LenField(
                    1,
                    TraceFixtures.StringAttribute(1, "host", "a"),
                    Fixed64Field(2, 100),
                    Fixed64Field(3, 500),
                    Fixed64Field(4, 3),
                    DoubleField(5, 6.0),
                    VarintField(6, 4),
                    Fixed64Field(7, 1),
                    LenField(8, VarintField(1, 2), LenField(2, Varint(1), Varint(1))),
                    LenField(9, VarintField(1, 1), LenField(2, Varint(0))),
                    VarintField(10, 1),
                    LenField(11, Exemplar()),
                    DoubleField(12, 1.0),
                    DoubleField(13, 3.0),
                    DoubleField(14, 0.1)),
                VarintField(2, 2)));

        // Metric 5, a summary: summary(11) { data_points(1) }. Point: start(2), time(3), count(4)=5, sum(5)=12.5,
        // quantile_values(6) { quantile(1)=0.5, value(2)=2.0 }, attributes(7) q="x", flags(8)=1.
        var summary = Join(
            StringField(1, "duration"),
            LenField(
                11,
                LenField(
                    1,
                    Fixed64Field(2, 100),
                    Fixed64Field(3, 600),
                    Fixed64Field(4, 5),
                    DoubleField(5, 12.5),
                    LenField(6, DoubleField(1, 0.5), DoubleField(2, 2.0)),
                    TraceFixtures.StringAttribute(7, "q", "x"),
                    VarintField(8, 1))));

        // Metric 6, name only: no data member of the oneof is set.
        var empty = Join(StringField(1, "nothing"));

        // ExportMetricsServiceRequest.resource_metrics(1) { resource(1) { attributes(1) service.name }, scope_metrics(2) {
        //   scope(1) { name(1), version(2), attributes(3) }, metrics(2) x6 } }
        return LenField(
            1,
            LenField(1, TraceFixtures.StringAttribute(1, "service.name", "curl-test")),
            LenField(
                2,
                LenField(1, StringField(1, "scope-a"), StringField(2, "1.0"), TraceFixtures.StringAttribute(3, "scope.key", "scope.value")),
                LenField(2, gauge),
                LenField(2, sum),
                LenField(2, histogram),
                LenField(2, exponentialHistogram),
                LenField(2, summary),
                LenField(2, empty)));
    }

    public const string Json = """
        {
          "resourceMetrics": [{
            "resource": { "attributes": [{ "key": "service.name", "value": { "stringValue": "curl-test" } }] },
            "scopeMetrics": [{
              "scope": { "name": "scope-a", "version": "1.0",
                         "attributes": [{ "key": "scope.key", "value": { "stringValue": "scope.value" } }] },
              "metrics": [
                {
                  "name": "temp", "description": "room temperature", "unit": "Cel",
                  "gauge": { "dataPoints": [
                    { "attributes": [{ "key": "room", "value": { "stringValue": "kitchen" } }],
                      "startTimeUnixNano": "100", "timeUnixNano": 200, "asInt": "21", "flags": 1,
                      "exemplars": [{ "timeUnixNano": "300", "asDouble": 1.5, "spanId": "a1a2a3a4a5a6a7a8",
                                      "traceId": "0102030405060708090A0B0C0D0E0F10", "asInt": 9,
                                      "filteredAttributes": [{ "key": "k", "value": { "stringValue": "v" } }] }] },
                    { "timeUnixNano": "250", "asDouble": 21.5 }
                  ] }
                },
                {
                  "name": "requests",
                  "sum": { "dataPoints": [{ "timeUnixNano": "300", "asInt": 42 }, { "asInt": "-5" }],
                           "aggregationTemporality": 2, "isMonotonic": true }
                },
                {
                  "name": "latency",
                  "histogram": { "dataPoints": [{
                      "attributes": [{ "key": "route", "value": { "stringValue": "/" } }],
                      "startTimeUnixNano": "100", "timeUnixNano": "400", "count": "4", "sum": 10.5,
                      "bucketCounts": ["1", 2, "1"], "explicitBounds": [5.0, 10],
                      "exemplars": [{ "timeUnixNano": "300", "asDouble": 1.5, "spanId": "a1a2a3a4a5a6a7a8",
                                      "traceId": "0102030405060708090a0b0c0d0e0f10", "asInt": "9",
                                      "filteredAttributes": [{ "key": "k", "value": { "stringValue": "v" } }] }],
                      "flags": 1, "min": 0.5, "max": 9.0 }],
                    "aggregationTemporality": 1 }
                },
                {
                  "name": "size",
                  "exponentialHistogram": { "dataPoints": [{
                      "attributes": [{ "key": "host", "value": { "stringValue": "a" } }],
                      "startTimeUnixNano": "100", "timeUnixNano": "500", "count": "3", "sum": 6.0, "scale": 2,
                      "zeroCount": "1",
                      "positive": { "offset": 1, "bucketCounts": ["1", "1"] },
                      "negative": { "offset": -1, "bucketCounts": ["0"] },
                      "flags": 1,
                      "exemplars": [{ "timeUnixNano": "300", "asDouble": 1.5, "spanId": "a1a2a3a4a5a6a7a8",
                                      "traceId": "0102030405060708090a0b0c0d0e0f10", "asInt": "9",
                                      "filteredAttributes": [{ "key": "k", "value": { "stringValue": "v" } }] }],
                      "min": 1.0, "max": 3.0, "zeroThreshold": 0.1 }],
                    "aggregationTemporality": 2 }
                },
                {
                  "name": "duration",
                  "summary": { "dataPoints": [{
                      "attributes": [{ "key": "q", "value": { "stringValue": "x" } }],
                      "startTimeUnixNano": "100", "timeUnixNano": "600", "count": "5", "sum": 12.5,
                      "quantileValues": [{ "quantile": 0.5, "value": 2.0 }], "flags": 1 }] }
                },
                { "name": "nothing" }
              ]
            }]
          }]
        }
        """;

    public static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(part => part)];

    /// <summary>Everything a metric carries, as one string, so two decodings are compared field for field.</summary>
    public static string Dump(OtlpMetric metric) => string.Join(
        '|',
        metric.Name,
        metric.Description,
        metric.Unit,
        metric.Type,
        metric.AggregationTemporality,
        metric.IsMonotonic,
        string.Join(';', metric.DataPoints.Select(Dump)),
        TraceFixtures.DumpAttributes(metric.ResourceAttributes),
        metric.ScopeName,
        metric.ScopeVersion,
        TraceFixtures.DumpAttributes(metric.ScopeAttributes));

    public static string Dump(OtlpDataPoint point) => string.Join(
        '/',
        TraceFixtures.DumpAttributes(point.Attributes),
        point.StartTimeUnixNano,
        point.TimeUnixNano,
        point.ValueType,
        point.Value,
        point.Count,
        point.Sum,
        point.Minimum,
        point.Maximum,
        string.Join(',', point.BucketCounts),
        string.Join(',', point.ExplicitBounds));
}
