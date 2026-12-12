using System.Text;
using static Surl.Otlp.MetricFixtures;
using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

[TestClass]
public sealed class OtlpLogDecoderTests
{
    private static OtlpLogDecodeResult Json(string json) => OtlpLogDecoder.DecodeJson(Encoding.UTF8.GetBytes(json));

    private static OtlpLogDecodeResult Protobuf(params byte[][] parts) => OtlpLogDecoder.DecodeProtobuf(Join(parts));

    private static OtlpLogDecodeResult ProtobufRecord(params byte[][] recordFields) =>
        Protobuf(LenField(1, LenField(2, LenField(2, Join(recordFields)))));

    private static OtlpLogDecodeResult JsonRecord(string recordMembers) =>
        Json("{\"resourceLogs\":[{\"scopeLogs\":[{\"logRecords\":[{" + recordMembers + "}]}]}]}");

    [TestMethod]
    public void DecodeProtobuf_MinimalHandWrittenBytes_IsOneLogRecord()
    {
        byte[] body =
        [
            0x0A, 0x10, // ExportLogsServiceRequest.resource_logs (1), 16 bytes
            0x12, 0x0E, // ResourceLogs.scope_logs (2), 14 bytes
            0x12, 0x0C, // ScopeLogs.log_records (2), 12 bytes
            0x09, 0x05, 0, 0, 0, 0, 0, 0, 0, // LogRecord.time_unix_nano (1) fixed64 = 5
            0x1A, 0x01, 0x78, // LogRecord.severity_text (3) = "x"
        ];

        var result = OtlpLogDecoder.DecodeProtobuf(body);

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(1, result.Logs);
        Assert.AreEqual("5", result.Logs[0].TimeUnixNano);
        Assert.AreEqual("x", result.Logs[0].SeverityText);
    }

    [TestMethod]
    public void DecodeProtobuf_ThreeRecords_KeepEveryFieldTheAdrNames()
    {
        AssertKept(OtlpLogDecoder.DecodeProtobuf(LogFixtures.Protobuf()));
    }

    [TestMethod]
    public void DecodeJson_ThreeRecords_KeepEveryFieldTheAdrNames()
    {
        AssertKept(Json(LogFixtures.Json));
    }

    [TestMethod]
    public void DecodeJson_TheSameExport_DecodesToTheSameRecordsAsProtobuf()
    {
        var fromProtobuf = OtlpLogDecoder.DecodeProtobuf(LogFixtures.Protobuf());

        var fromJson = Json(LogFixtures.Json);

        // The JSON export leaves out record 1's... nothing: only its second and third records carry no ids, times or text.
        CollectionAssert.AreEqual(fromProtobuf.Logs.Select(LogFixtures.Dump).ToArray(), fromJson.Logs.Select(LogFixtures.Dump).ToArray());
    }

    private static void AssertKept(OtlpLogDecodeResult result)
    {
        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(3, result.Logs);
        var greeting = result.Logs[0];
        Assert.AreEqual("1000", greeting.TimeUnixNano);
        Assert.AreEqual("1001", greeting.ObservedTimeUnixNano);
        Assert.AreEqual(9u, greeting.SeverityNumber);
        Assert.AreEqual("INFO", greeting.SeverityText);
        Assert.AreEqual("string", greeting.BodyType);
        Assert.AreEqual("hello", greeting.Body);
        Assert.AreEqual("http.method", greeting.Attributes[0].Key);
        Assert.AreEqual(2u, greeting.DroppedAttributesCount);
        Assert.AreEqual(1u, greeting.Flags);
        Assert.AreEqual(TraceFixtures.TraceIdHex, greeting.TraceId);
        Assert.AreEqual(TraceFixtures.SpanAHex, greeting.SpanId);
        Assert.AreEqual("greeting", greeting.EventName);
        Assert.AreEqual("service.name", greeting.ResourceAttributes[0].Key);
        Assert.AreEqual("scope-a", greeting.ScopeName);
        Assert.AreEqual("1.0", greeting.ScopeVersion);
        Assert.AreEqual("scope.key", greeting.ScopeAttributes[0].Key);

        var structured = result.Logs[1];
        Assert.AreEqual(17u, structured.SeverityNumber);
        Assert.AreEqual("kvlist", structured.BodyType);
        Assert.AreEqual(
            """{"kvlistValue":{"values":[{"key":"a","value":{"intValue":"1"}},{"key":"b","value":{"arrayValue":{"values":[{"boolValue":true},{"doubleValue":0.5},{"bytesValue":"AQID"},{}]}}}]}}""",
            structured.Body);

        var bare = result.Logs[2];
        Assert.AreEqual("none", bare.BodyType);
        Assert.AreEqual(string.Empty, bare.Body);
        Assert.AreEqual("0", bare.TimeUnixNano);
        Assert.AreEqual(0u, bare.SeverityNumber);
        Assert.AreEqual(string.Empty, bare.TraceId);
        Assert.AreEqual(string.Empty, bare.SpanId);
        Assert.AreEqual(string.Empty, bare.EventName);
    }

    [TestMethod]
    public void Decode_EveryBodyType_IsItsOtlpJsonText()
    {
        Assert.AreEqual("""{"boolValue":false}""", ProtobufRecord(LenField(5, VarintField(2, 0))).Logs[0].Body);
        Assert.AreEqual("""{"intValue":"-7"}""", ProtobufRecord(LenField(5, VarintField(3, ulong.MaxValue - 6))).Logs[0].Body);
        Assert.AreEqual("""{"doubleValue":0.5}""", ProtobufRecord(LenField(5, DoubleField(4, 0.5))).Logs[0].Body);
        Assert.AreEqual("""{"doubleValue":"NaN"}""", ProtobufRecord(LenField(5, DoubleField(4, double.NaN))).Logs[0].Body);
        Assert.AreEqual("""{"bytesValue":"AQID"}""", ProtobufRecord(LenField(5, LenField(7, [1, 2, 3]))).Logs[0].Body);
        Assert.AreEqual("""{"arrayValue":{"values":[]}}""", ProtobufRecord(LenField(5, LenField(5))).Logs[0].Body);
        Assert.AreEqual("""{"arrayValue":{"values":[{"stringValue":"a\\b"}]}}""", ProtobufRecord(LenField(5, LenField(5, LenField(1, StringField(1, "a\\b"))))).Logs[0].Body);
        Assert.AreEqual("""{"doubleValue":"Infinity"}""", JsonRecord("\"body\":{\"doubleValue\":\"Infinity\"}").Logs[0].Body);
        Assert.AreEqual("""{"kvlistValue":{"values":[]}}""", JsonRecord("\"body\":{\"kvlistValue\":{}}").Logs[0].Body);
        Assert.AreEqual("none", ProtobufRecord(LenField(5)).Logs[0].BodyType);
        Assert.AreEqual(string.Empty, ProtobufRecord(LenField(5)).Logs[0].Body);
    }

    [TestMethod]
    public void DecodeJson_OriginalSnakeCaseNames_AreReadAsCamelCase()
    {
        var result = Json("""
            {"resource_logs":[{"scope_logs":[{"log_records":[{"time_unix_nano":"4","severity_number":5,"event_name":"e",
            "observed_time_unix_nano":"6","dropped_attributes_count":1,"body":{"string_value":"b"}}]}]}]}
            """);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("4", result.Logs[0].TimeUnixNano);
        Assert.AreEqual("6", result.Logs[0].ObservedTimeUnixNano);
        Assert.AreEqual(5u, result.Logs[0].SeverityNumber);
        Assert.AreEqual("e", result.Logs[0].EventName);
        Assert.AreEqual("b", result.Logs[0].Body);
    }

    [TestMethod]
    public void Decode_EmptyBodyAndEmptyObject_AreSuccessWithNoRecords()
    {
        Assert.IsTrue(OtlpLogDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).IsSuccess);
        Assert.IsEmpty(OtlpLogDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).Logs);
        Assert.IsTrue(Json("{}").IsSuccess);
    }

    [TestMethod]
    public void DecodeProtobuf_TruncatedAnywhere_IsNeverAnException()
    {
        var body = LogFixtures.Protobuf();

        for (var length = 0; length < body.Length; length++)
        {
            var result = OtlpLogDecoder.DecodeProtobuf(body.AsMemory(0, length));

            Assert.AreEqual(result.IsSuccess, result.Malformed == OtlpMalformed.None);
            Assert.IsTrue(result.IsSuccess || result.Logs.Count == 0);
        }

        Assert.AreEqual(OtlpMalformed.TruncatedField, OtlpLogDecoder.DecodeProtobuf(body.AsMemory(0, body.Length - 1)).Malformed);
    }

    [TestMethod]
    public void DecodeJson_TruncatedAnywhere_IsInvalidJson()
    {
        var body = Encoding.UTF8.GetBytes(LogFixtures.Json);

        for (var length = 0; length < body.Length - 1; length++)
        {
            Assert.AreEqual(OtlpMalformed.InvalidJson, OtlpLogDecoder.DecodeJson(body.AsMemory(0, length)).Malformed);
        }
    }

    [TestMethod]
    public void DecodeProtobuf_WrongWireTypesAndIds_AreNamed()
    {
        // LogRecord.time_unix_nano (1) as a varint; flags (8) as a varint; body (5) as a varint.
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufRecord(VarintField(1, 1)).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufRecord(VarintField(8, 1)).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufRecord(VarintField(5, 1)).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufRecord(LenField(9, [1, 2])).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufRecord(LenField(10, [1, 2])).Malformed);
        Assert.IsTrue(ProtobufRecord(LenField(9, []), LenField(10, [])).IsSuccess);
    }

    [TestMethod]
    public void Decode_SeverityNumberPast24AndCountPastUInt32_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufRecord(VarintField(2, 25)).Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufRecord(VarintField(7, 1UL << 32)).Malformed);
        Assert.IsTrue(ProtobufRecord(VarintField(2, 24)).IsSuccess);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonRecord("\"severityNumber\":25").Malformed);
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonRecord("\"severityNumber\":\"SEVERITY_NUMBER_INFO\"").Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_GroupAndBadFieldNumber_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, Protobuf([0x0B]).Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidFieldNumber, Protobuf([0x00]).Malformed);
    }

    [TestMethod]
    public void DecodeJson_BadInputs_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json("{").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, Json("[]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonRecord("\"severityText\":3").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonRecord("\"body\":\"text\"").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidHexId, JsonRecord("\"traceId\":\"zz020304050607080910111213141516\"").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, JsonRecord("\"spanId\":\"0102\"").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidBase64, JsonRecord("\"body\":{\"bytesValue\":\"%%\"}").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonRecord("\"flags\":4294967296").Malformed);
    }
}
