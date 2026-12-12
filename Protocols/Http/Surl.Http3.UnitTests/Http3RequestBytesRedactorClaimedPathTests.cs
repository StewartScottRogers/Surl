using System.Buffers;
using System.Text;
using Surl.Hpack;
using Surl.Qpack;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// A redactor made with a claimed path withholds the <c>DATA</c> payloads of every request stream whose
/// <c>HEADERS</c> named it, in both directions, and logs every other stream as before (ADR-0182, amendment 38).
/// </summary>
[TestClass]
public sealed class Http3RequestBytesRedactorClaimedPathTests
{
    private static readonly byte[] Stars = "****"u8.ToArray();

    private static bool ClaimsToken(string target) => target == "/oauth2/token";

    private static byte[] Varint(ulong value)
    {
        var bytes = new byte[QuicVariableLengthInteger.EncodedLength(value)];
        QuicVariableLengthInteger.Write(bytes, value);

        return bytes;
    }

    private static byte[] Frame(ulong type, byte[] payload) => Join(Varint(type), Varint((ulong)payload.Length), payload);

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] Head(string path) =>
        Frame(Http3FrameType.Headers, new QpackEncoder(HpackStringCoding.Raw).EncodeFieldSection(
            [new QpackFieldLine(":method", "POST"), new QpackFieldLine(":path", path)]));

    private static byte[] DataFrame(string text) => Frame(Http3FrameType.Data, Encoding.ASCII.GetBytes(text));

    private static Http3RequestBytesRedactor Claiming() => new([], null, null, ClaimsToken);

    private static byte[] Stream(Http3RequestBytesRedactor redactor, long streamId, params byte[][] chunks)
    {
        var output = new ArrayBufferWriter<byte>();
        foreach (var chunk in chunks)
        {
            redactor.RedactStream(streamId, chunk, output);
        }

        return output.WrittenSpan.ToArray();
    }

    private static byte[] SentStream(Http3RequestBytesRedactor redactor, long streamId, params byte[][] chunks)
    {
        var output = new ArrayBufferWriter<byte>();
        foreach (var chunk in chunks)
        {
            redactor.RedactSentStream(streamId, chunk, output);
        }

        return output.WrittenSpan.ToArray();
    }

    private static byte[] PayloadPiece(Http3RequestBytesRedactor redactor, long streamId, byte[] payload)
    {
        var output = new ArrayBufferWriter<byte>();
        redactor.RedactFramePayload(streamId, payload, output);

        return output.WrittenSpan.ToArray();
    }

    [TestMethod]
    public void RedactStream_DataFollowingAClaimedHeadsInOneChunk_IsWithheld()
    {
        var head = Head("/oauth2/token");
        var data = DataFrame("client_secret=planted");

        var logged = Stream(Claiming(), 0, Join(head, data));

        CollectionAssert.AreEqual(Join(head, data[..2], Stars), logged);
    }

    [TestMethod]
    public void RedactStream_DataInALaterChunkOfAClaimedStream_IsWithheld()
    {
        var head = Head("/oauth2/token");
        var data = DataFrame("client_secret=planted");

        var logged = Stream(Claiming(), 0, head, data);

        CollectionAssert.AreEqual(Join(head, data[..2], Stars), logged);
    }

    [TestMethod]
    public void RedactStream_DataOfAnUnclaimedStream_IsLoggedAsReceived()
    {
        var bytes = Join(Head("/file"), DataFrame("plain-body"));

        CollectionAssert.AreEqual(bytes, Stream(Claiming(), 0, bytes));
    }

    [TestMethod]
    public void RedactStream_ClaimedAndUnclaimedStreamsSideBySide_WithholdOnlyTheClaimedOnesData()
    {
        var redactor = Claiming();
        var claimed = Join(Head("/oauth2/token"), DataFrame("secret-one"));
        var other = Join(Head("/file"), DataFrame("plain-two"));

        var loggedClaimed = Stream(redactor, 0, claimed);
        var loggedOther = Stream(redactor, 4, other);

        Assert.DoesNotContain("secret-one", Encoding.ASCII.GetString(loggedClaimed));
        CollectionAssert.AreEqual(other, loggedOther);
    }

    [TestMethod]
    public void RedactStream_WithNoClaimingFunction_DataIsLoggedAsBefore()
    {
        var bytes = Join(Head("/oauth2/token"), DataFrame("client_secret=planted"));

        CollectionAssert.AreEqual(bytes, Stream(new Http3RequestBytesRedactor(), 0, bytes));
    }

    [TestMethod]
    public void RedactStream_HeadsThatCannotBeReadWhileAPathIsClaimed_WithholdTheStreamsData()
    {
        var unreadableHead = Frame(Http3FrameType.Headers, [0xFF, 0xFF, 0xFF]);
        var data = DataFrame("client_secret=planted");

        var logged = Stream(Claiming(), 0, Join(unreadableHead, data));

        CollectionAssert.AreEqual(Join(unreadableHead[..2], Stars, data[..2], Stars), logged);
    }

    [TestMethod]
    public void RedactStream_HeadsThatRunPastTheChunkWhileAPathIsClaimed_WithholdTheStreamsData()
    {
        var head = Head("/file");
        var data = DataFrame("client_secret=planted");

        var logged = Stream(Claiming(), 0, head[..4], Join(head[4..], data));

        Assert.DoesNotContain("planted", Encoding.ASCII.GetString(logged));
    }

    [TestMethod]
    public void RedactStream_EmptyDataOfAClaimedStream_WritesItsHeaderAlone()
    {
        var empty = Frame(Http3FrameType.Data, []);

        CollectionAssert.AreEqual(Join(Head("/oauth2/token"), empty), Stream(Claiming(), 0, Join(Head("/oauth2/token"), empty)));
    }

    [TestMethod]
    public void RedactFramePayload_PieceOfAClaimedStream_IsWithheld()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));

        CollectionAssert.AreEqual(Stars, PayloadPiece(redactor, 0, "client_secret=planted"u8.ToArray()));
    }

    [TestMethod]
    public void RedactFramePayload_EmptyPieceOfAClaimedStream_WritesNothing()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));

        Assert.IsEmpty(PayloadPiece(redactor, 0, []));
    }

    [TestMethod]
    public void RedactFramePayload_PieceOfAnUnclaimedStream_IsWrittenAsReceived()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/file"));

        CollectionAssert.AreEqual("plain"u8.ToArray(), PayloadPiece(redactor, 0, "plain"u8.ToArray()));
    }

    [TestMethod]
    public void RedactFramePayload_PieceOfAUnidirectionalStream_IsWrittenAsReceived()
    {
        CollectionAssert.AreEqual("plain"u8.ToArray(), PayloadPiece(Claiming(), 2, "plain"u8.ToArray()));
    }

    [TestMethod]
    public void RedactFramePayload_WithNoClaimingFunction_IsWrittenAsReceived()
    {
        CollectionAssert.AreEqual("plain"u8.ToArray(), PayloadPiece(new Http3RequestBytesRedactor(), 0, "plain"u8.ToArray()));
    }

    [TestMethod]
    public void RedactFramePayload_PieceOfAStreamThatMayHaveBeenForgotten_IsWithheld()
    {
        var redactor = Claiming();
        for (var index = 0; index <= Http3RequestBytesRedactor.MaxRememberedStreamsPerDirection; index++)
        {
            Stream(redactor, index * 4L, Head("/oauth2/token"));
        }

        CollectionAssert.AreEqual(Stars, PayloadPiece(redactor, 0, "plain"u8.ToArray()));
    }

    [TestMethod]
    public void RedactFramePayload_ANullOutput_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => Claiming().RedactFramePayload(0, [], null!));

    [TestMethod]
    public void RedactSentStream_DataOfAClaimedStream_IsWithheldWhateverTheChunking()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));
        var answerHead = Frame(Http3FrameType.Headers, [1, 2, 3]);
        var answerData = DataFrame("{\"access_token\":\"tok-planted\"}");
        var all = Join(answerHead, answerData);

        var whole = SentStream(redactor, 0, all);
        var byteByByte = SentStream(redactor, 0, [.. all.Select(value => new[] { value })]);

        var expected = Join(answerHead, answerData[..2], Stars);
        CollectionAssert.AreEqual(expected, whole);
        CollectionAssert.AreEqual(expected, byteByByte);
    }

    [TestMethod]
    public void RedactSentStream_AFrameTypeSplitInsideItsVariableLengthInteger_IsLoggedAsSent()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));

        var logged = SentStream(redactor, 0, [0x40], [0x21, 0x01, 0x07]);

        CollectionAssert.AreEqual(new byte[] { 0x40, 0x21, 0x01, 0x07 }, logged);
    }

    [TestMethod]
    public void RedactSentStream_DataOfAnUnclaimedStream_IsLoggedAsSent()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/file"));
        var answer = Join(Frame(Http3FrameType.Headers, [1, 2, 3]), DataFrame("plain-answer"));

        CollectionAssert.AreEqual(answer, SentStream(redactor, 0, answer));
    }

    [TestMethod]
    public void RedactSentStream_EmptyDataOfAClaimedStream_WritesItsHeaderAlone()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));
        var empty = Frame(Http3FrameType.Data, []);

        CollectionAssert.AreEqual(empty, SentStream(redactor, 0, empty));
    }

    [TestMethod]
    public void RedactSentStream_WithNoClaimingFunction_IsLoggedAsSent()
    {
        var answer = DataFrame("plain-answer");

        CollectionAssert.AreEqual(answer, SentStream(new Http3RequestBytesRedactor(), 0, answer));
    }

    [TestMethod]
    public void RedactSentStream_OnAUnidirectionalStream_IsLoggedAsSent()
    {
        var bytes = DataFrame("plain");

        CollectionAssert.AreEqual(bytes, SentStream(Claiming(), 3, bytes));
    }

    [TestMethod]
    public void RedactSentStream_OnAStreamThatMayHaveBeenForgotten_IsWithheld()
    {
        var redactor = Claiming();
        for (var index = 0; index <= Http3RequestBytesRedactor.MaxRememberedStreamsPerDirection; index++)
        {
            SentStream(redactor, index * 4L, [0x00]);
        }

        CollectionAssert.AreEqual(Stars, SentStream(redactor, 0, [0x00, 0x05]));
    }

    [TestMethod]
    public void RedactSentFramePayload_PieceOfAClaimedStream_IsWithheld()
    {
        var redactor = Claiming();
        Stream(redactor, 0, Head("/oauth2/token"));
        var output = new ArrayBufferWriter<byte>();

        redactor.RedactSentFramePayload(0, "tok-planted"u8, output);

        CollectionAssert.AreEqual(Stars, output.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void RedactSentStreamAndPayload_ANullOutput_Throw()
    {
        var redactor = Claiming();

        Assert.ThrowsExactly<ArgumentNullException>(() => redactor.RedactSentStream(0, [], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => redactor.RedactSentFramePayload(0, [], null!));
    }
}
