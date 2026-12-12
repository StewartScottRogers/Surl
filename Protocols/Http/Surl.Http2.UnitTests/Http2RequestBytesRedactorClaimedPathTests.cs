using System.Buffers;
using System.Text;
using Surl.Hpack;

namespace Surl.Http2;

/// <summary>
/// A redactor made with a claimed path withholds the <c>DATA</c> of every stream whose request was of it, in both
/// directions, and logs every other stream as before (ADR-0182, amendment 38).
/// </summary>
[TestClass]
public sealed class Http2RequestBytesRedactorClaimedPathTests
{
    private static readonly byte[] Stars = "****"u8.ToArray();

    private static bool ClaimsToken(string target) => target == "/oauth2/token";

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] Request(HpackEncoder encoder, int streamId, string path) =>
        Http2FrameEncoder.Encode(new Http2HeadersFrame(
            streamId,
            encoder.Encode([new HpackHeaderField(":method", "POST"), new HpackHeaderField(":path", path)]),
            false,
            true));

    private static byte[] Data(int streamId, string text) =>
        Http2FrameEncoder.Encode(new Http2DataFrame(streamId, Encoding.ASCII.GetBytes(text), true));

    private static byte[] ReceivedBytes(Http2RequestBytesRedactor redactor, byte[] bytes)
    {
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact(bytes, output);
        redactor.Flush(output);

        return output.WrittenSpan.ToArray();
    }

    private static byte[] SentBytes(Http2RequestBytesRedactor redactor, params byte[][] chunks)
    {
        var output = new ArrayBufferWriter<byte>();
        foreach (var chunk in chunks)
        {
            redactor.RedactSent(chunk, output);
        }

        return output.WrittenSpan.ToArray();
    }

    private static Http2RequestBytesRedactor Claiming() => new([], ClaimsToken);

    private static byte[] Preface => Http2ConnectionPreface.Preface.ToArray();

    [TestMethod]
    public void Redact_DataOfAClaimedStream_IsWithheldAndOtherStreamsAreNot()
    {
        var encoder = new HpackEncoder(stringCoding: HpackStringCoding.Raw);
        var claimedHead = Request(encoder, 1, "/oauth2/token");
        var otherHead = Request(encoder, 3, "/file?x=1");
        var claimedData = Data(1, "client_secret=planted");
        var otherData = Data(3, "plain-body");

        var logged = ReceivedBytes(Claiming(), Join(Preface, claimedHead, claimedData, otherHead, otherData));

        Assert.AreEqual(Join(Preface, claimedHead, claimedData[..9], Stars, otherHead, otherData).Length, logged.Length);
        CollectionAssert.AreEqual(Join(Preface, claimedHead, claimedData[..9], Stars, otherHead, otherData), logged);
    }

    [TestMethod]
    public void Redact_WithNoClaimingFunction_DataIsLoggedAsBefore()
    {
        var encoder = new HpackEncoder(stringCoding: HpackStringCoding.Raw);
        var stream = Join(Preface, Request(encoder, 1, "/oauth2/token"), Data(1, "client_secret=planted"));

        CollectionAssert.AreEqual(stream, ReceivedBytes(new Http2RequestBytesRedactor([], null), stream));
    }

    [TestMethod]
    public void RedactSent_DataOfAClaimedStream_IsWithheldWhateverTheChunking()
    {
        var encoder = new HpackEncoder(stringCoding: HpackStringCoding.Raw);
        var redactor = Claiming();
        ReceivedBytes(redactor, Join(Preface, Request(encoder, 1, "/oauth2/token"), Data(1, "x"), Request(encoder, 3, "/file"), Data(3, "y")));
        var settings = Http2FrameEncoder.Encode(new Http2SettingsFrame(false, []));
        var claimedAnswer = Data(1, "{\"access_token\":\"tok-planted\"}");
        var otherAnswer = Data(3, "plain-answer");
        var all = Join(settings, claimedAnswer, otherAnswer);

        var wholeLogged = SentBytes(Claiming().WithClaimedStream(1), all);
        var byteByByte = SentBytes(redactor, [.. all.Select(value => new[] { value }).ToArray()]);

        var expected = Join(settings, claimedAnswer[..9], Stars, otherAnswer);
        CollectionAssert.AreEqual(expected, wholeLogged);
        CollectionAssert.AreEqual(expected, byteByByte);
    }

    [TestMethod]
    public void RedactSent_AnEmptyDataFrameOfAClaimedStream_WritesItsHeaderAlone()
    {
        var encoder = new HpackEncoder(stringCoding: HpackStringCoding.Raw);
        var redactor = Claiming().WithClaimedStream(1);
        var empty = Http2FrameEncoder.Encode(new Http2DataFrame(1, [], true));

        CollectionAssert.AreEqual(empty, SentBytes(redactor, empty));
    }

    [TestMethod]
    public void RedactSent_WithNoClaimingFunction_WritesWhatWasSent()
    {
        var frames = Join(Data(1, "abc"), Data(3, "def"));

        CollectionAssert.AreEqual(frames, SentBytes(new Http2RequestBytesRedactor(), frames));
    }

    [TestMethod]
    public void RedactSent_ANullOutput_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => Claiming().RedactSent([], null!));
}

internal static class Http2RequestBytesRedactorClaimedPathTestExtensions
{
    // Feeds the redactor the preface and a claimed request on one stream, as the connection's request side would.
    public static Http2RequestBytesRedactor WithClaimedStream(this Http2RequestBytesRedactor redactor, int streamId)
    {
        var encoder = new HpackEncoder(stringCoding: HpackStringCoding.Raw);
        var head = Http2FrameEncoder.Encode(new Http2HeadersFrame(
            streamId,
            encoder.Encode([new HpackHeaderField(":method", "POST"), new HpackHeaderField(":path", "/oauth2/token")]),
            false,
            true));
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact(Http2ConnectionPreface.Preface.ToArray(), output);
        redactor.Redact(head, output);

        return redactor;
    }
}
