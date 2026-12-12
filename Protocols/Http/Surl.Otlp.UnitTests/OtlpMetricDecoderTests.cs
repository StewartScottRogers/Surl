using System.Text;
using static Surl.Otlp.MetricFixtures;
using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

[TestClass]
public sealed class OtlpMetricDecoderTests
{
    private static OtlpMetricDecodeResult Json(string json) => OtlpMetricDecoder.DecodeJson(Encoding.UTF8.GetBytes(json));

    private static OtlpMetricDecodeResult Protobuf(params byte[][] parts) => OtlpMetricDecoder.DecodeProtobuf(Join(parts));

    private static OtlpMetricDecodeResult ProtobufMetric(params byte[][] metricFields) =>
        Protobuf(LenField(1, LenField(2, LenField(2, Join(metricFields)))));

    private static OtlpMetricDecodeResult JsonMetric(string metricMembers) =>
        Json("{\"resourceMetrics\":[{\"scopeMetrics\":[{\"metrics\":[{" + metricMembers + "}]}]}]}");

    /// <summary>A metric whose data member (gauge 5, sum 7, histogram 9, exponential histogram 10, summary 11) holds the given data point fields.</summary>
    private static OtlpMetricDecodeResult ProtobufPoint(int dataField, params byte[][] pointFields) =>
        ProtobufMetric(LenField(dataField, LenField(1, Join(pointFields))));

    private static OtlpMetricDecodeResult JsonPoint(string dataMember, string pointMembers) =>
        JsonMetric("\"" + dataMember + "\":{\"dataPoints\":[{" + pointMembers + "}]}");

    [TestMethod]
    public void DecodeProtobuf_MinimalHandWrittenBytes_IsOneGaugeWithAnInt()
    {
        byte[] body =
        [
            0x0A, 0x14, // ExportMetricsServiceRequest.resource_metrics (1), 20 bytes
            0x12, 0x12, // ResourceMetrics.scope_metrics (2), 18 bytes
            0x12, 0x10, // ScopeMetrics.metrics (2), 16 bytes
            0x0A, 0x01, 0x6D, // Metric.name (1) = "m"
            0x2A, 0x0B, // Metric.gauge (5), 11 bytes
            0x0A, 0x09, // Gauge.data_points (1), 9 bytes
            0x31, 0x07, 0, 0, 0, 0, 0, 0, 0, // NumberDataPoint.as_int (6) fixed64 = 7
        ];

        var result = OtlpMetricDecoder.DecodeProtobuf(body);

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(1, result.Metrics);
        Assert.AreEqual("m", result.Metrics[0].Name);
        Assert.AreEqual("gauge", result.Metrics[0].Type);
        Assert.AreEqual("int", result.Metrics[0].DataPoints[0].ValueType);
        Assert.AreEqual("7", result.Metrics[0].DataPoints[0].Value);
    }

    [TestMethod]
    public void DecodeProtobuf_AllFiveMetricTypes_KeepWhatTheAdrFixes()
    {
        var result = OtlpMetricDecoder.DecodeProtobuf(MetricFixtures.Protobuf());

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(6, result.Metrics);
        AssertKept(result.Metrics);
    }

    [TestMethod]
    public void DecodeJson_AllFiveMetricTypes_KeepWhatTheAdrFixes()
    {
        var result = Json(MetricFixtures.Json);

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(6, result.Metrics);
        AssertKept(result.Metrics);
    }

    [TestMethod]
    public void DecodeJson_TheSameExport_DecodesToTheSameRecordsAsProtobuf()
    {
        var fromProtobuf = OtlpMetricDecoder.DecodeProtobuf(MetricFixtures.Protobuf());

        var fromJson = Json(MetricFixtures.Json);

        CollectionAssert.AreEqual(fromProtobuf.Metrics.Select(Dump).ToArray(), fromJson.Metrics.Select(Dump).ToArray());
    }

    private static void AssertKept(IReadOnlyList<OtlpMetric> metrics)
    {
        var gauge = metrics[0];
        Assert.AreEqual("temp", gauge.Name);
        Assert.AreEqual("room temperature", gauge.Description);
        Assert.AreEqual("Cel", gauge.Unit);
        Assert.AreEqual("gauge", gauge.Type);
        Assert.AreEqual(string.Empty, gauge.AggregationTemporality);
        Assert.IsFalse(gauge.IsMonotonic);
        Assert.AreEqual("service.name", gauge.ResourceAttributes[0].Key);
        Assert.AreEqual("scope-a", gauge.ScopeName);
        Assert.AreEqual("1.0", gauge.ScopeVersion);
        Assert.AreEqual("scope.key", gauge.ScopeAttributes[0].Key);
        Assert.HasCount(2, gauge.DataPoints);
        Assert.AreEqual("room", gauge.DataPoints[0].Attributes[0].Key);
        Assert.AreEqual("100", gauge.DataPoints[0].StartTimeUnixNano);
        Assert.AreEqual("200", gauge.DataPoints[0].TimeUnixNano);
        Assert.AreEqual("int", gauge.DataPoints[0].ValueType);
        Assert.AreEqual("21", gauge.DataPoints[0].Value);
        Assert.AreEqual(string.Empty, gauge.DataPoints[0].Count);
        Assert.AreEqual("double", gauge.DataPoints[1].ValueType);
        Assert.AreEqual("21.5", gauge.DataPoints[1].Value);
        Assert.AreEqual("0", gauge.DataPoints[1].StartTimeUnixNano);

        var sum = metrics[1];
        Assert.AreEqual("sum", sum.Type);
        Assert.AreEqual("cumulative", sum.AggregationTemporality);
        Assert.IsTrue(sum.IsMonotonic);
        Assert.AreEqual("42", sum.DataPoints[0].Value);
        Assert.AreEqual("-5", sum.DataPoints[1].Value);

        var histogram = metrics[2];
        Assert.AreEqual("histogram", histogram.Type);
        Assert.AreEqual("delta", histogram.AggregationTemporality);
        Assert.IsFalse(histogram.IsMonotonic);
        var bucketed = histogram.DataPoints[0];
        Assert.AreEqual("4", bucketed.Count);
        Assert.AreEqual("10.5", bucketed.Sum);
        Assert.AreEqual("0.5", bucketed.Minimum);
        Assert.AreEqual("9", bucketed.Maximum);
        CollectionAssert.AreEqual(new[] { "1", "2", "1" }, bucketed.BucketCounts.ToArray());
        CollectionAssert.AreEqual(new[] { "5", "10" }, bucketed.ExplicitBounds.ToArray());
        Assert.AreEqual("none", bucketed.ValueType);

        // An exponential histogram and a summary keep count and sum only; their buckets, quantiles and exemplars are dropped.
        var exponential = metrics[3];
        Assert.AreEqual("exponential_histogram", exponential.Type);
        Assert.AreEqual("cumulative", exponential.AggregationTemporality);
        Assert.AreEqual("3", exponential.DataPoints[0].Count);
        Assert.AreEqual("6", exponential.DataPoints[0].Sum);
        Assert.AreEqual(string.Empty, exponential.DataPoints[0].Minimum);
        Assert.AreEqual(string.Empty, exponential.DataPoints[0].Maximum);
        Assert.IsEmpty(exponential.DataPoints[0].BucketCounts);

        var summary = metrics[4];
        Assert.AreEqual("summary", summary.Type);
        Assert.AreEqual(string.Empty, summary.AggregationTemporality);
        Assert.AreEqual("5", summary.DataPoints[0].Count);
        Assert.AreEqual("12.5", summary.DataPoints[0].Sum);
        Assert.AreEqual("q", summary.DataPoints[0].Attributes[0].Key);

        var nothing = metrics[5];
        Assert.AreEqual("nothing", nothing.Name);
        Assert.AreEqual("none", nothing.Type);
        Assert.IsEmpty(nothing.DataPoints);
    }

    [TestMethod]
    public void Decode_PointWithNothingSet_GetsTheProtoDefaultsOfItsType()
    {
        var gauge = ProtobufPoint(5).Metrics[0];
        var sum = ProtobufPoint(7).Metrics[0];
        var histogram = ProtobufPoint(9).Metrics[0];
        var exponential = ProtobufPoint(10).Metrics[0];
        var summary = ProtobufPoint(11).Metrics[0];

        AssertDefaults(gauge, string.Empty, string.Empty, string.Empty);
        AssertDefaults(sum, "unspecified", string.Empty, string.Empty);
        AssertDefaults(histogram, "unspecified", "0", string.Empty);
        AssertDefaults(exponential, "unspecified", "0", string.Empty);
        AssertDefaults(summary, string.Empty, "0", "0");
        CollectionAssert.AreEqual(
            new[] { gauge, sum, histogram, exponential, summary }.Select(Dump).ToArray(),
            new[] { JsonPoint("gauge", string.Empty), JsonPoint("sum", string.Empty), JsonPoint("histogram", string.Empty), JsonPoint("exponential_histogram", string.Empty), JsonPoint("summary", string.Empty) }
                .Select(result => Dump(result.Metrics[0])).ToArray());
    }

    private static void AssertDefaults(OtlpMetric metric, string temporality, string count, string sum)
    {
        var point = metric.DataPoints[0];
        Assert.AreEqual(temporality, metric.AggregationTemporality);
        Assert.AreEqual(count, point.Count);
        Assert.AreEqual(sum, point.Sum);
        Assert.AreEqual("none", point.ValueType);
        Assert.AreEqual(string.Empty, point.Value);
        Assert.AreEqual("0", point.TimeUnixNano);
    }

    [TestMethod]
    public void Decode_TwoOneofMembers_TheLastOneSentReplacesTheEarlierWhole()
    {
        var protobuf = ProtobufMetric(LenField(5, LenField(1, Fixed64Field(6, 1))), LenField(7, LenField(1, Fixed64Field(6, 2)), VarintField(3, 1)));
        var json = JsonMetric("\"gauge\":{\"dataPoints\":[{\"asInt\":1}]},\"sum\":{\"dataPoints\":[{\"asInt\":2}],\"isMonotonic\":true}");

        foreach (var result in new[] { protobuf, json })
        {
            Assert.AreEqual("sum", result.Metrics[0].Type);
            Assert.HasCount(1, result.Metrics[0].DataPoints);
            Assert.AreEqual("2", result.Metrics[0].DataPoints[0].Value);
            Assert.IsTrue(result.Metrics[0].IsMonotonic);
        }
    }

    [TestMethod]
    public void Decode_IntThenDoubleInOnePoint_TheLastOneSentWins()
    {
        var protobuf = ProtobufPoint(5, Fixed64Field(6, 1), DoubleField(4, 2.5));
        var json = JsonPoint("gauge", "\"asInt\":1,\"asDouble\":2.5");

        foreach (var result in new[] { protobuf, json })
        {
            Assert.AreEqual("double", result.Metrics[0].DataPoints[0].ValueType);
            Assert.AreEqual("2.5", result.Metrics[0].DataPoints[0].Value);
        }
    }

    [TestMethod]
    public void DecodeProtobuf_BucketsAndBoundsSentUnpacked_AreRead()
    {
        // The same repeated fields without packing: one fixed64-typed field per element.
        var result = ProtobufPoint(9, Fixed64Field(6, 1), Fixed64Field(6, 2), DoubleField(7, 0.5), DoubleField(7, 1.5));

        CollectionAssert.AreEqual(new[] { "1", "2" }, result.Metrics[0].DataPoints[0].BucketCounts.ToArray());
        CollectionAssert.AreEqual(new[] { "0.5", "1.5" }, result.Metrics[0].DataPoints[0].ExplicitBounds.ToArray());
    }

    [TestMethod]
    public void Decode_NotANumberAndInfinity_AreKeptAsTheirNames()
    {
        var protobuf = ProtobufPoint(5, DoubleField(4, double.NaN));
        var json = JsonPoint("gauge", "\"asDouble\":\"NaN\"");
        var infinity = JsonPoint("gauge", "\"asDouble\":\"-Infinity\"");

        Assert.AreEqual("NaN", protobuf.Metrics[0].DataPoints[0].Value);
        Assert.AreEqual("NaN", json.Metrics[0].DataPoints[0].Value);
        Assert.AreEqual("-Infinity", infinity.Metrics[0].DataPoints[0].Value);
    }

    [TestMethod]
    public void DecodeJson_OriginalSnakeCaseNames_AreReadAsCamelCase()
    {
        var result = Json("""
            {"resource_metrics":[{"scope_metrics":[{"metrics":[{"name":"h","exponential_histogram":{"aggregation_temporality":1,
            "data_points":[{"time_unix_nano":"9","zero_count":"1","zero_threshold":0.5}]}}]}]}]}
            """);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("exponential_histogram", result.Metrics[0].Type);
        Assert.AreEqual("delta", result.Metrics[0].AggregationTemporality);
        Assert.AreEqual("9", result.Metrics[0].DataPoints[0].TimeUnixNano);
    }

    [TestMethod]
    public void Decode_EmptyBodyAndEmptyObject_AreSuccessWithNoMetrics()
    {
        Assert.IsTrue(OtlpMetricDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).IsSuccess);
        Assert.IsEmpty(OtlpMetricDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).Metrics);
        Assert.IsTrue(Json("{}").IsSuccess);
    }

    [TestMethod]
    public void DecodeProtobuf_TruncatedAnywhere_IsNeverAnException()
    {
        var body = MetricFixtures.Protobuf();

        for (var length = 0; length < body.Length; length++)
        {
            var result = OtlpMetricDecoder.DecodeProtobuf(body.AsMemory(0, length));

            Assert.AreEqual(result.IsSuccess, result.Malformed == OtlpMalformed.None);
            Assert.IsTrue(result.IsSuccess || result.Metrics.Count == 0);
        }

        Assert.AreEqual(OtlpMalformed.TruncatedField, OtlpMetricDecoder.DecodeProtobuf(body.AsMemory(0, body.Length - 1)).Malformed);
    }

    [TestMethod]
    public void DecodeJson_TruncatedAnywhere_IsInvalidJson()
    {
        var body = Encoding.UTF8.GetBytes(MetricFixtures.Json);

        for (var length = 0; length < body.Length - 1; length++)
        {
            Assert.AreEqual(OtlpMalformed.InvalidJson, OtlpMetricDecoder.DecodeJson(body.AsMemory(0, length)).Malformed);
        }
    }

    [TestMethod]
    public void DecodeProtobuf_WrongWireTypes_AreNamed()
    {
        // Metric.name (1) as a varint; NumberDataPoint.as_double (4) as a varint; Sum.is_monotonic (3) as fixed64.
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufMetric(VarintField(1, 1)).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufPoint(5, VarintField(4, 1)).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufMetric(LenField(7, Fixed64Field(3, 1))).Malformed);
        // Metric.gauge (5) as a varint.
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufMetric(VarintField(5, 1)).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_BadBucketCounts_AreNamed()
    {
        // bucket_counts (6) of 7 bytes is not a whole number of fixed64 values; sent as a varint it is the wrong wire type.
        Assert.AreEqual(OtlpMalformed.TruncatedField, ProtobufPoint(9, LenField(6, Repeat(1, 7))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufPoint(9, VarintField(6, 1)).Malformed);
        // Exponential histogram bucket_counts (2) ending inside a varint, then sent as fixed64.
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, ProtobufPoint(10, LenField(8, LenField(2, [0x80]))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufPoint(10, LenField(8, Fixed64Field(2, 1))).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_ExemplarWithBadIds_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufPoint(5, LenField(5, LenField(4, [1]))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufPoint(5, LenField(5, LenField(5, [1]))).Malformed);
        Assert.IsTrue(ProtobufPoint(5, LenField(5, LenField(4, []), LenField(5, []))).IsSuccess);
    }

    [TestMethod]
    public void DecodeProtobuf_EnumsAndCountsOutOfRange_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufMetric(LenField(7, VarintField(2, 3))).Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufMetric(LenField(9, VarintField(2, 3))).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_GroupAndBadFieldNumber_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, Protobuf([0x0B]).Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidFieldNumber, Protobuf([0x00]).Malformed);
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, Protobuf([0x80]).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_AttributeValueNestedPast64Levels_IsNamed()
    {
        var value = StringField(1, "leaf");
        for (var level = 0; level < 65; level++)
        {
            value = LenField(5, LenField(1, value));
        }

        var result = ProtobufPoint(5, LenField(7, StringField(1, "k"), LenField(2, value)));

        Assert.AreEqual(OtlpMalformed.NestingTooDeep, result.Malformed);
    }

    [TestMethod]
    public void DecodeJson_NotJsonOrTooDeepOrWrongRoot_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json("not json").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json(string.Concat(Enumerable.Repeat("[", 600))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, Json("[]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, Json("{\"resourceMetrics\":{}}").Malformed);
    }

    [TestMethod]
    public void DecodeJson_WrongKindsAndRanges_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonMetric("\"sum\":{\"aggregationTemporality\":\"AGGREGATION_TEMPORALITY_DELTA\"}").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonMetric("\"sum\":{\"aggregationTemporality\":3}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonMetric("\"sum\":{\"isMonotonic\":1}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonPoint("histogram", "\"bucketCounts\":\"1\"").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonPoint("histogram", "\"explicitBounds\":[true]").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonPoint("histogram", "\"bucketCounts\":[-1]").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonPoint("gauge", "\"asInt\":\"9223372036854775808\"").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonPoint("gauge", "\"asDouble\":\"fast\"").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonMetric("\"name\":5").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonMetric("\"gauge\":[]").Malformed);
    }

    [TestMethod]
    public void DecodeJson_DroppedMembersAreStillChecked()
    {
        Assert.AreEqual(OtlpMalformed.InvalidHexId, JsonPoint("gauge", "\"exemplars\":[{\"traceId\":\"zz020304050607080910111213141516\"}]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, JsonPoint("gauge", "\"exemplars\":[{\"spanId\":\"01\"}]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonPoint("gauge", "\"exemplars\":{}").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonPoint("exponential_histogram", "\"positive\":{\"bucketCounts\":[\"x\"]}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonPoint("summary", "\"quantileValues\":[{\"quantile\":true}]").Malformed);
        Assert.IsTrue(JsonPoint("gauge", "\"exemplars\":[{\"spanId\":\"\",\"traceId\":\"\"}]").IsSuccess);
    }
}
