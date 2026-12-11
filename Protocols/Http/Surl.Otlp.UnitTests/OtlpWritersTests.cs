using System.Text;

namespace Surl.Otlp;

[TestClass]
public sealed class OtlpWritersTests
{
    [TestMethod]
    public void WriteEmptyResponse_Protobuf_IsZeroBytes()
    {
        Assert.IsEmpty(OtlpResponseWriter.WriteEmptyResponse(OtlpEncoding.Protobuf));
    }

    [TestMethod]
    public void WriteEmptyResponse_Json_IsAnEmptyObject()
    {
        Assert.AreEqual("{}", Encoding.ASCII.GetString(OtlpResponseWriter.WriteEmptyResponse(OtlpEncoding.Json)));
    }

    [TestMethod]
    public void Write_Protobuf_IsCodeThreeAndTheFixedMessage()
    {
        var body = OtlpStatusWriter.Write(OtlpEncoding.Protobuf, OtlpMalformed.TruncatedVarint);

        // 0x08 0x03 = code (1) 3; 0x12 0x10 = message (2), 16 bytes "truncated varint".
        byte[] expected = [0x08, 0x03, 0x12, 0x10, .. "truncated varint"u8];
        CollectionAssert.AreEqual(expected, body);
    }

    [TestMethod]
    public void Write_Json_IsCodeThreeAndTheFixedMessage()
    {
        var body = OtlpStatusWriter.Write(OtlpEncoding.Json, OtlpMalformed.WrongIdLength);

        Assert.AreEqual("{\"code\":3,\"message\":\"wrong id length\"}", Encoding.ASCII.GetString(body));
    }

    [TestMethod]
    public void MessageFor_EveryMember_HasItsOwnShortPlainMessage()
    {
        var messages = Enum.GetValues<OtlpMalformed>().Select(OtlpStatusWriter.MessageFor).ToArray();

        Assert.HasCount(messages.Distinct().Count(), messages);
        Assert.IsTrue(messages.All(message => message.Length is > 0 and < 128 && message.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == ' ')));
    }
}

