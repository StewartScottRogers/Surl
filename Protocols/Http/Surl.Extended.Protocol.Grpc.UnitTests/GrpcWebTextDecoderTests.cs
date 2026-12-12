using System.Text;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The base64 of <c>grpc-web-text</c> (RFC 4648 section 4; PROTOCOL-WEB "Text-encoded (response)
/// streams"): groups of 4, padding anywhere, decoding going on after it (ADR-0116 amendment 2, decision 12).
/// </summary>
[TestClass]
public sealed class GrpcWebTextDecoderTests
{
    // RFC 4648 section 10: "foobar" is "Zm9vYmFy"; "fo" is "Zm8="; "f" is "Zg==".
    [TestMethod]
    public void Decode_PiecesSplitMidGroup_GiveTheBytesAsEachGroupCompletes()
    {
        var decoder = new GrpcWebTextDecoder(100);

        var first = decoder.Decode("Zm9"u8);
        var second = decoder.Decode("vYmFy"u8);

        Assert.IsEmpty(first);
        Assert.AreEqual("foobar", Encoding.ASCII.GetString(second));
        decoder.Complete();
    }

    [TestMethod]
    public void Decode_PaddingEndingAGroupMidBody_IsFollowedByMoreGroups()
    {
        var decoder = new GrpcWebTextDecoder(100);

        var decoded = decoder.Decode("Zm8=Zg==Zm9v"u8);

        Assert.AreEqual("fo" + "f" + "foo", Encoding.ASCII.GetString(decoded));
    }

    [TestMethod]
    public void Complete_AfterAPartialGroup_IsRequestMessageDidNotParse()
    {
        var decoder = new GrpcWebTextDecoder(100);
        decoder.Decode("Zm9"u8);

        var failure = Assert.ThrowsExactly<GrpcCallException>(decoder.Complete);

        Assert.AreEqual(GrpcStatus.RequestMessageDidNotParse, failure.Status);
    }

    [TestMethod]
    [DataRow("Zm9!")]
    [DataRow("Zm=v")]
    [DataRow("=Zm9")]
    [DataRow("Zm9\n")]
    public void Decode_AGroupThatIsNotBase64_IsRequestMessageDidNotParse(string group)
    {
        var decoder = new GrpcWebTextDecoder(100);

        var failure = Assert.ThrowsExactly<GrpcCallException>(() => decoder.Decode(Encoding.ASCII.GetBytes(group)));

        Assert.AreEqual(GrpcStatus.RequestMessageDidNotParse, failure.Status);
    }

    [TestMethod]
    public void Decode_PastFourThirdsOfTheDecodedLimitRoundedUpToAGroup_IsCallLargerThanTheLimit()
    {
        var decoder = new GrpcWebTextDecoder(4);

        // 4 decoded bytes are at most 8 characters.
        decoder.Decode("Zm9vYmFy"u8);
        var failure = Assert.ThrowsExactly<GrpcCallException>(() => decoder.Decode("Z"u8));

        Assert.AreEqual(GrpcStatus.CallLargerThanTheLimit, failure.Status);
    }

    [TestMethod]
    public void Decode_WithTheLargestLimit_HasNoEncodedBound()
    {
        var decoder = new GrpcWebTextDecoder(long.MaxValue);

        var decoded = decoder.Decode("Zm9vYmFy"u8);

        Assert.AreEqual("foobar", Encoding.ASCII.GetString(decoded));
    }
}
