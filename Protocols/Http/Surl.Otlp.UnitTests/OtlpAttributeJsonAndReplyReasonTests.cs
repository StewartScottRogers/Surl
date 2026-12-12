namespace Surl.Otlp;

/// <summary>How attributes are shown as OTLP JSON and how a refused reply is put in words.</summary>
[TestClass]
public sealed class OtlpAttributeJsonAndReplyReasonTests
{
    [TestMethod]
    public void Of_AttributesOfEveryShape_IsAnArrayOfKeyAndTypedValue()
    {
        OtlpAttribute[] attributes =
        [
            new("a", OtlpValue.Scalar("string", "x")),
            new("b", OtlpValue.Scalar("int", "7")),
            new("c", OtlpValue.Array([OtlpValue.Scalar("bool", "true")])),
        ];

        Assert.AreEqual(
            "[{\"key\":\"a\",\"value\":{\"stringValue\":\"x\"}},{\"key\":\"b\",\"value\":{\"intValue\":\"7\"}},"
            + "{\"key\":\"c\",\"value\":{\"arrayValue\":{\"values\":[{\"boolValue\":true}]}}}]",
            OtlpAttributeJson.Of(attributes));
        Assert.AreEqual("[]", OtlpAttributeJson.Of([]));
    }

    [TestMethod]
    public void OfValue_AValue_IsItsAnyValueObject()
    {
        Assert.AreEqual("{\"stringValue\":\"x\"}", OtlpAttributeJson.OfValue(OtlpValue.Scalar("string", "x")));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => OtlpAttributeJson.Of(null!));
        Assert.Throws<ArgumentNullException>(() => OtlpAttributeJson.OfValue(null!));
        Assert.Throws<ArgumentNullException>(() => OtlpReplyReason.Of(null!));
    }

    [TestMethod]
    public void Reason_OfAJsonStatusAProtobufStatusAnd415_IsTheFixedMessage()
    {
        var json = new OtlpReply(400, "application/json", OtlpStatusWriter.Write(OtlpEncoding.Json, OtlpMalformed.WrongIdLength));
        var protobuf = new OtlpReply(400, "application/x-protobuf", OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.TruncatedVarint));

        Assert.AreEqual("wrong id length", OtlpReplyReason.Of(json));
        Assert.AreEqual("truncated varint", OtlpReplyReason.Of(protobuf));
        StringAssert.Contains(OtlpReplyReason.Of(new OtlpReply(415, null, [])), "content type");
    }
}
