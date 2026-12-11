using System.Text;
using static Surl.Otlp.ProtoBytes;

namespace Surl.Otlp;

[TestClass]
public sealed class OtlpTraceDecoderTests
{
    private static OtlpTraceDecodeResult Json(string json) => OtlpTraceDecoder.DecodeJson(Encoding.UTF8.GetBytes(json));

    private static OtlpTraceDecodeResult Protobuf(params byte[][] parts) => OtlpTraceDecoder.DecodeProtobuf(parts.SelectMany(part => part).ToArray());

    private static OtlpTraceDecodeResult ProtobufSpan(params byte[][] spanFields) =>
        Protobuf(LenField(1, LenField(2, LenField(2, [.. spanFields.SelectMany(part => part)]))));

    private static OtlpTraceDecodeResult JsonSpan(string spanMembers) =>
        Json("{\"resourceSpans\":[{\"scopeSpans\":[{\"spans\":[{" + spanMembers + "}]}]}]}");

    private static OtlpTraceDecodeResult JsonAttribute(string valueJson) =>
        JsonSpan("\"attributes\":[{\"key\":\"k\",\"value\":" + valueJson + "}]");

    private static string Nested(string open, string inner, string close, int levels) =>
        string.Concat(Enumerable.Repeat(open, levels)) + inner + string.Concat(Enumerable.Repeat(close, levels));

    [TestMethod]
    public void DecodeProtobuf_MinimalHandWrittenBytes_IsOneSpan()
    {
        byte[] body =
        [
            0x0A, 0x23, // ExportTraceServiceRequest.resource_spans (1), 35 bytes
            0x12, 0x21, // ResourceSpans.scope_spans (2), 33 bytes
            0x12, 0x1F, // ScopeSpans.spans (2), 31 bytes
            0x0A, 0x10, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, // Span.trace_id (1), 16 bytes
            0x12, 0x08, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7, 0xA8, // Span.span_id (2), 8 bytes
            0x2A, 0x01, 0x78, // Span.name (5) = "x"
        ];

        var result = OtlpTraceDecoder.DecodeProtobuf(body);

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(1, result.Spans);
        Assert.AreEqual(TraceFixtures.TraceIdHex, result.Spans[0].TraceId);
        Assert.AreEqual(TraceFixtures.SpanAHex, result.Spans[0].SpanId);
        Assert.AreEqual("x", result.Spans[0].Name);
        Assert.AreEqual(string.Empty, result.Spans[0].ParentSpanId);
        Assert.AreEqual("unspecified", result.Spans[0].Kind);
        Assert.AreEqual("unset", result.Spans[0].StatusCode);
    }

    [TestMethod]
    public void DecodeProtobuf_TwoSpansWithAttributes_DecodesEveryRecord()
    {
        var result = OtlpTraceDecoder.DecodeProtobuf(TraceFixtures.Protobuf());

        Assert.IsTrue(result.IsSuccess);
        Assert.HasCount(2, result.Spans);
        var parent = result.Spans[0];
        var child = result.Spans[1];
        Assert.AreEqual(parent.SpanId, child.ParentSpanId);
        Assert.AreEqual("client", parent.Kind);
        Assert.AreEqual("error", parent.StatusCode);
        Assert.AreEqual("boom", parent.StatusMessage);
        Assert.AreEqual("1700000000000000000", parent.StartTimeUnixNano);
        Assert.AreEqual(1u, parent.Flags);
        Assert.AreEqual("int", parent.Attributes[1].Value.Type);
        Assert.AreEqual("200", parent.Attributes[1].Value.Text);
        Assert.AreEqual("bool", parent.Events[0].Attributes[0].Value.Type);
        Assert.AreEqual("true", parent.Events[0].Attributes[0].Value.Text);
        Assert.AreEqual("0.5", child.Attributes[0].Value.Text);
        Assert.AreEqual("AQID", child.Attributes[1].Value.Text);
        Assert.HasCount(2, child.Attributes[2].Value.Items);
        Assert.AreEqual("inner", child.Attributes[3].Value.Pairs[0].Key);
        Assert.AreEqual("none", child.Attributes[4].Value.Type);
        Assert.AreEqual("service.name", child.ResourceAttributes[0].Key);
        Assert.AreEqual("scope-a", child.ScopeName);
        Assert.AreEqual("1.0", child.ScopeVersion);
    }

    [TestMethod]
    public void DecodeJson_TheSameExport_DecodesToTheSameRecordsAsProtobuf()
    {
        var fromProtobuf = OtlpTraceDecoder.DecodeProtobuf(TraceFixtures.Protobuf());

        var fromJson = Json(TraceFixtures.Json);

        Assert.IsTrue(fromJson.IsSuccess);
        CollectionAssert.AreEqual(fromProtobuf.Spans.Select(TraceFixtures.Dump).ToArray(), fromJson.Spans.Select(TraceFixtures.Dump).ToArray());
        Assert.AreEqual("1700000000500000000", fromJson.Spans[0].EndTimeUnixNano);
        Assert.AreEqual(TraceFixtures.TraceIdHex, fromJson.Spans[0].TraceId);
    }

    [TestMethod]
    public void DecodeJson_OriginalSnakeCaseNames_AreReadAsCamelCase()
    {
        var result = Json("""
            {"resource_spans":[{"scope_spans":[{"spans":[{"trace_id":"0102030405060708090a0b0c0d0e0f10","span_id":"a1a2a3a4a5a6a7a8",
            "start_time_unix_nano":"5","dropped_attributes_count":6,
            "attributes":[{"key":"k","value":{"string_value":"v"}},{"key":"m","value":{"kvlist_value":{"values":[]}}}]}]}]}]}
            """);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("5", result.Spans[0].StartTimeUnixNano);
        Assert.AreEqual(6u, result.Spans[0].DroppedAttributesCount);
        Assert.AreEqual("v", result.Spans[0].Attributes[0].Value.Text);
        Assert.AreEqual("kvlist", result.Spans[0].Attributes[1].Value.Type);
    }

    [TestMethod]
    public void DecodeProtobuf_EmptyBodyAndEmptyJsonObject_AreSuccessWithNoSpans()
    {
        Assert.IsEmpty(OtlpTraceDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).Spans);
        Assert.IsTrue(OtlpTraceDecoder.DecodeProtobuf(ReadOnlyMemory<byte>.Empty).IsSuccess);
        Assert.IsTrue(Json("{}").IsSuccess);
    }

    [TestMethod]
    public void DecodeJson_NullMembersAndZeroIds_AreKeptAsSent()
    {
        var result = JsonSpan("\"traceId\":\"00000000000000000000000000000000\",\"spanId\":\"0000000000000000\",\"name\":null,\"endTimeUnixNano\":\"0\"");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("00000000000000000000000000000000", result.Spans[0].TraceId);
        Assert.AreEqual(string.Empty, result.Spans[0].Name);
    }

    [TestMethod]
    public void DecodeProtobuf_TruncatedVarint_IsNamed()
    {
        var result = Protobuf([0x0A, 0x80]);

        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, result.Malformed);
        // A length of 5 with one byte left.
        Assert.AreEqual(OtlpMalformed.TruncatedField, Protobuf([0x0A, 0x05, 0x01]).Malformed);
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, Protobuf([0x80]).Malformed);
        Assert.IsEmpty(result.Spans);
    }

    [TestMethod]
    public void DecodeProtobuf_WrongWireType_IsNamed()
    {
        // resource_spans (1) sent as a varint instead of a length-delimited message.
        Assert.AreEqual(OtlpMalformed.WrongWireType, Protobuf([0x08, 0x01]).Malformed);
        // Span.start_time_unix_nano (7) sent as a varint instead of fixed64.
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufSpan(VarintField(7, 1)).Malformed);
        // Span.trace_id (1) sent as a varint.
        Assert.AreEqual(OtlpMalformed.WrongWireType, ProtobufSpan(VarintField(1, 1)).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_IdOfTheWrongLength_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufSpan(LenField(1, [1, 2, 3])).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufSpan(LenField(2, Repeat(1, 16))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufSpan(LenField(4, [1])).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufSpan(LenField(13, LenField(1, [1]))).Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, ProtobufSpan(LenField(13, LenField(2, []))).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_GroupAndBadFieldNumber_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, Protobuf([0x0B]).Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidFieldNumber, Protobuf([0x00]).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_EnumAndCountsOutOfRange_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufSpan(VarintField(6, 6)).Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufSpan(LenField(15, VarintField(3, 3))).Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, ProtobufSpan(VarintField(10, 1UL << 32)).Malformed);
    }

    [TestMethod]
    public void DecodeProtobuf_ValueNestedPast64Levels_IsNamedAndExactly64Passes()
    {
        static byte[] NestedArray(int levels)
        {
            var value = StringField(1, "leaf");
            for (var level = 1; level < levels; level++)
            {
                value = LenField(5, LenField(1, value));
            }

            return LenField(9, StringField(1, "k"), LenField(2, value));
        }

        Assert.IsTrue(ProtobufSpan(NestedArray(64)).IsSuccess);
        Assert.AreEqual(OtlpMalformed.NestingTooDeep, ProtobufSpan(NestedArray(65)).Malformed);
    }

    [TestMethod]
    public void DecodeJson_NotJson_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json("{").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json(string.Empty).Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidJson, Json(Nested("[", string.Empty, "]", 600)).Malformed);
    }

    [TestMethod]
    public void DecodeJson_WrongKindsOfValue_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.WrongJsonType, Json("[]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, Json("{\"resourceSpans\":{}}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonSpan("\"name\":5").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonSpan("\"attributes\":[5]").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonSpan("\"startTimeUnixNano\":true").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("5").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("{\"boolValue\":\"yes\"}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("{\"intValue\":true}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("{\"doubleValue\":true}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("{\"arrayValue\":[]}").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongJsonType, JsonAttribute("{\"arrayValue\":{\"values\":{}}}").Malformed);
    }

    [TestMethod]
    public void DecodeJson_IdOfTheWrongLengthOrNotHex_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.WrongIdLength, JsonSpan("\"traceId\":\"0102\"").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, JsonSpan("\"spanId\":\"\"").Malformed);
        Assert.AreEqual(OtlpMalformed.WrongIdLength, JsonSpan("\"parentSpanId\":\"01\"").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidHexId, JsonSpan("\"spanId\":\"zzzzzzzzzzzzzzzz\"").Malformed);
        Assert.AreEqual(OtlpMalformed.InvalidHexId, JsonSpan("\"traceId\":\"0102030405060708090a0b0c0d0e0f1g\"").Malformed);
    }

    [TestMethod]
    public void DecodeJson_EnumGivenAsNameOrOutOfRange_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonSpan("\"kind\":\"SPAN_KIND_SERVER\"").Malformed);
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonSpan("\"kind\":\"2\"").Malformed);
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonSpan("\"status\":{\"code\":\"STATUS_CODE_ERROR\"}").Malformed);
        Assert.AreEqual(OtlpMalformed.EnumNotInteger, JsonSpan("\"kind\":true").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"kind\":9").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"kind\":-1").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"kind\":1.5").Malformed);
    }

    [TestMethod]
    public void DecodeJson_NumbersOutOfRange_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"startTimeUnixNano\":\"-1\"").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"startTimeUnixNano\":\"abc\"").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"startTimeUnixNano\":1.5").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonSpan("\"droppedAttributesCount\":4294967296").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonAttribute("{\"intValue\":\"x\"}").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonAttribute("{\"intValue\":1.5}").Malformed);
        Assert.AreEqual(OtlpMalformed.NumberOutOfRange, JsonAttribute("{\"doubleValue\":\"abc\"}").Malformed);
    }

    [TestMethod]
    public void DecodeJson_ScalarSpellings_AreRead()
    {
        var result = JsonSpan("""
            "attributes":[
              {"key":"a","value":{"doubleValue":"NaN"}},
              {"key":"b","value":{"intValue":-5}},
              {"key":"c","value":{"boolValue":false}},
              {"key":"d","value":{"stringValue":null}},
              {"key":"e","value":null},
              {"value":{"stringValue":"nokey"}}
            ]
            """);

        Assert.IsTrue(result.IsSuccess);
        var attributes = result.Spans[0].Attributes;
        Assert.AreEqual("NaN", attributes[0].Value.Text);
        Assert.AreEqual("-5", attributes[1].Value.Text);
        Assert.AreEqual("false", attributes[2].Value.Text);
        Assert.AreEqual("none", attributes[3].Value.Type);
        Assert.AreEqual("none", attributes[4].Value.Type);
        Assert.AreEqual(string.Empty, attributes[5].Key);
    }

    [TestMethod]
    public void DecodeJson_BytesNotBase64_IsNamed()
    {
        Assert.AreEqual(OtlpMalformed.InvalidBase64, JsonAttribute("{\"bytesValue\":\"!!!\"}").Malformed);
    }

    [TestMethod]
    public void DecodeJson_ValueNestedPast64Levels_IsNamedAndExactly64Passes()
    {
        static string NestedArray(int levels) =>
            Nested("{\"arrayValue\":{\"values\":[", "{\"stringValue\":\"leaf\"}", "]}}", levels - 1);

        Assert.IsTrue(JsonAttribute(NestedArray(64)).IsSuccess);
        Assert.AreEqual(OtlpMalformed.NestingTooDeep, JsonAttribute(NestedArray(65)).Malformed);
    }

    [TestMethod]
    public void DecodeJson_NullValuesList_IsAnEmptyList()
    {
        var result = JsonAttribute("{\"arrayValue\":{\"values\":null,\"other\":1}}");

        Assert.IsTrue(result.IsSuccess);
        Assert.IsEmpty(result.Spans[0].Attributes[0].Value.Items);
    }

    [TestMethod]
    public void Decode_UnknownFieldInsideAValueAndAnEmptyParentId_AreSkippedAndKept()
    {
        var protobuf = ProtobufSpan(
            LenField(4),
            LenField(9, StringField(1, "k"), LenField(2, StringField(1, "v"), VarintField(99, 1))));
        var json = JsonAttribute("{\"stringValue\":\"v\",\"unknownValue\":1}");

        Assert.IsTrue(protobuf.IsSuccess);
        Assert.AreEqual(string.Empty, protobuf.Spans[0].ParentSpanId);
        Assert.AreEqual("v", protobuf.Spans[0].Attributes[0].Value.Text);
        Assert.AreEqual("v", json.Spans[0].Attributes[0].Value.Text);
    }

    [TestMethod]
    public void Decode_BoolFalseAndDoubleBeyondRange_AreHandled()
    {
        var protobuf = ProtobufSpan(LenField(9, StringField(1, "k"), LenField(2, VarintField(2, 0))));

        Assert.AreEqual("false", protobuf.Spans[0].Attributes[0].Value.Text);
        Assert.AreEqual("Infinity", JsonAttribute("{\"doubleValue\":1e999}").Spans[0].Attributes[0].Value.Text);
    }
}


