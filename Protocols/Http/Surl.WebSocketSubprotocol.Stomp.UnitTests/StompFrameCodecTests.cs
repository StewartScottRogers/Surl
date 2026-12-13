using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

// Written from STOMP 1.2: "STOMP Frames" (and its Augmented BNF), "Value Encoding", "Repeated Header Entries", "Header
// content-length" and "Heart-beating".
[TestClass]
public sealed class StompFrameCodecTests
{
    private static StompFrameReading Read(string text) => StompFrameReader.Read(Encoding.UTF8.GetBytes(text));

    [TestMethod]
    public void Read_TheSpecificationsSendExample_IsASendFrame()
    {
        var reading = Read("SEND\ndestination:/queue/a\ncontent-type:text/plain\n\nhello queue a\0");

        var frame = reading.Frame!;
        Assert.AreEqual("SEND", frame.Command);
        Assert.AreEqual("/queue/a", frame.Header("destination"));
        Assert.AreEqual("text/plain", frame.Header("content-type"));
        Assert.IsNull(frame.Header("absent"));
        Assert.AreEqual("hello queue a", Encoding.UTF8.GetString(frame.Body.Span));
        Assert.IsFalse(reading.IsHeartBeat);
    }

    [TestMethod]
    public void Read_LinesEndedCrLf_AndLineEndsAfterTheNul_AreAccepted()
    {
        var reading = Read("\r\n\nSEND\r\ndestination:/topic/a\r\n\r\nbody\0\r\n\n");

        Assert.AreEqual("body", Encoding.UTF8.GetString(reading.Frame!.Body.Span));
        Assert.AreEqual("/topic/a", reading.Frame.Header("destination"));
    }

    [TestMethod]
    public void Read_AFrameWithNoHeadersAndNoBody_IsAFrame()
    {
        var reading = Read("DISCONNECT\n\n\0");

        Assert.AreEqual("DISCONNECT", reading.Frame!.Command);
        Assert.IsEmpty(reading.Frame.Headers);
        Assert.IsTrue(reading.Frame.Body.IsEmpty);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\n")]
    [DataRow("\r\n\r\n\n")]
    public void Read_NothingButLineEnds_IsAHeartBeat(string text)
    {
        var reading = Read(text);

        Assert.IsTrue(reading.IsHeartBeat);
        Assert.IsNull(reading.Frame);
        Assert.IsNull(reading.Problem);
    }

    [TestMethod]
    public void Read_ARepeatedHeader_KeepsTheFirst()
    {
        var reading = Read("SEND\nfoo:first\nfoo:second\ndestination:/topic/a\n\n\0");

        Assert.AreEqual("first", reading.Frame!.Header("foo"));
        Assert.HasCount(2, reading.Frame.Headers);
    }

    [TestMethod]
    public void Read_ContentLength_FramesABodyThatHoldsNulOctets()
    {
        var reading = Read("SEND\ncontent-length:5\n\nab\0cd\0");

        CollectionAssert.AreEqual(new[] { (byte)'a', (byte)'b', (byte)0, (byte)'c', (byte)'d' }, reading.Frame!.Body.ToArray());
    }

    [TestMethod]
    public void Read_ContentLength_CountsOctetsNotCharacters()
    {
        var reading = Read("SEND\ncontent-length:2\n\né\0");

        Assert.AreEqual("é", Encoding.UTF8.GetString(reading.Frame!.Body.Span));
    }

    [TestMethod]
    public void Read_HeadersAreUnescaped_ExceptOnConnectAndStomp()
    {
        var send = Read("SEND\na\\cb:x\\ny\\r\\\\z\n\n\0").Frame!;
        var connect = Read("CONNECT\na\\cb:x\\ny\n\n\0").Frame!;
        var stomp = Read("STOMP\nhost:a\\b\n\n\0").Frame!;

        Assert.AreEqual("x\ny\r\\z", send.Header("a:b"));
        Assert.AreEqual("x\\ny", connect.Header("a\\cb"));
        Assert.AreEqual("a\\b", stomp.Header("host"));
    }

    [TestMethod]
    [DataRow("SEND\n\n")]
    [DataRow("SEND\ndestination:/a")]
    [DataRow("SEND\ndestination:/a\n")]
    [DataRow("SEND\ndestination:/a\n\nno nul")]
    [DataRow("SEND\n:value\n\n\0")]
    [DataRow("SEND\nno colon here\n\n\0")]
    [DataRow("SEND\nbad:\\x\n\n\0")]
    [DataRow("SEND\nbad\\x:value\n\n\0")]
    [DataRow("SEND\nbad:trailing\\\n\n\0")]
    [DataRow("SEND\ncontent-length:abc\n\n\0")]
    [DataRow("SEND\ncontent-length:-1\n\n\0")]
    [DataRow("SEND\ncontent-length:3\n\nab\0")]
    [DataRow("SEND\ncontent-length:2\n\nabc\0")]
    [DataRow("SEND\n\nbody\0trailing")]
    [DataRow("\0")]
    public void Read_NotAFrame_IsMalformed(string text)
    {
        var reading = Read(text);

        Assert.IsNull(reading.Frame);
        Assert.AreEqual(StompErrors.MalformedFrame, reading.Problem);
        Assert.IsFalse(reading.IsHeartBeat);
    }

    [TestMethod]
    public void Read_MoreThanTheMostHeaders_IsTooManyHeaders()
    {
        var headers = string.Concat(Enumerable.Range(0, StompFrameReader.MaxHeaders + 1).Select(index => $"h{index}:v\n"));
        var atTheLimit = string.Concat(Enumerable.Range(0, StompFrameReader.MaxHeaders).Select(index => $"h{index}:v\n"));

        Assert.AreEqual(StompErrors.TooManyHeaders, Read("SEND\n" + headers + "\n\0").Problem);
        Assert.IsNotNull(Read("SEND\n" + atTheLimit + "\n\0").Frame);
    }

    [TestMethod]
    public void Encode_AFrame_IsCommandHeadersEmptyLineBodyNul()
    {
        var frame = new StompFrame(
            "MESSAGE",
            [new("destination", "/topic/a"), new("note", "a:b\r\n\\")],
            Encoding.UTF8.GetBytes("body"));

        Assert.AreEqual("MESSAGE\ndestination:/topic/a\nnote:a\\cb\\r\\n\\\\\n\nbody\0", StompFrameWriter.Encode(frame));
    }

    [TestMethod]
    public void Encode_Connected_IsNeverEscaped()
    {
        var frame = new StompFrame("CONNECTED", new KeyValuePair<string, string>("server", "a:b"));

        Assert.AreEqual("CONNECTED\nserver:a:b\n\n\0", StompFrameWriter.Encode(frame));
    }

    [TestMethod]
    public void Decode_AndEncode_AreInverse()
    {
        const string Value = "line\r\nwith:colon\\and slash";

        Assert.AreEqual(Value, StompHeaderEscaping.Decode(StompHeaderEscaping.Encode(Value)));
        Assert.AreEqual("plain", StompHeaderEscaping.Decode("plain"));
        Assert.IsNull(StompHeaderEscaping.Decode("bad\\t"));
        Assert.IsNull(StompHeaderEscaping.Decode("bad\\"));
    }

    [TestMethod]
    [DataRow(null, true, 0L, 0L)]
    [DataRow("0,0", true, 0L, 0L)]
    [DataRow("10000,20000", true, 10000L, 20000L)]
    [DataRow("1", false, 0L, 0L)]
    [DataRow("1,2,3", false, 0L, 0L)]
    [DataRow("a,2", false, 0L, 0L)]
    [DataRow("1,b", false, 0L, 0L)]
    [DataRow("-1,2", false, 0L, 0L)]
    public void TryParse_ReadsTheHeartBeatHeader(string? value, bool expected, long canSend, long wants)
    {
        Assert.AreEqual(expected, StompHeartBeat.TryParse(value, out var heartBeat));
        Assert.AreEqual(new StompHeartBeat(canSend, wants), heartBeat);
    }

    [TestMethod]
    [DataRow(1000L, 500L, 1000L)]
    [DataRow(500L, 1000L, 1000L)]
    [DataRow(0L, 1000L, 0L)]
    [DataRow(1000L, 0L, 0L)]
    public void Negotiated_IsTheLargerOfTheTwo_OrNoneWhenEitherIsZero(long canSend, long wants, long expected)
    {
        Assert.AreEqual(expected, StompHeartBeat.Negotiated(canSend, wants));
        Assert.AreEqual("10,20", new StompHeartBeat(10, 20).ToString());
    }

    [TestMethod]
    public void Frame_AnErrorWithADetailAndExtraHeaders_CarriesThemAfterTheMessage()
    {
        var error = StompErrors.Frame("Oops", "why", "r", [new("version", "1.2")]);

        Assert.AreEqual("ERROR\nmessage:Oops\nreceipt-id:r\nversion:1.2\ncontent-type:text/plain\ncontent-length:3\n\nwhy\0", StompFrameWriter.Encode(error));
        Assert.AreEqual("ERROR\nmessage:Oops\n\n\0", StompFrameWriter.Encode(StompErrors.Frame("Oops", string.Empty, null, null)));
    }

    [TestMethod]
    [DataRow("CONNECT\nlogin:u\npasscode:pw\n\n\0", "CONNECT\nlogin:u\npasscode:****\n\n\0")]
    [DataRow("STOMP\r\npasscode:pw\r\npasscode:again\r\n\r\n\0", "STOMP\r\npasscode:****\r\npasscode:****\r\n\r\n\0")]
    [DataRow("\nCONNECT\npasscode:pw", "\nCONNECT\npasscode:****")]
    [DataRow("CONNECT\nlogin:u\n\npasscode:in-the-body\0", "CONNECT\nlogin:u\n\npasscode:in-the-body\0")]
    [DataRow("SEND\npasscode:pw\n\n\0", "SEND\npasscode:pw\n\n\0")]
    [DataRow("", "")]
    [DataRow("CONNECT", "CONNECT")]
    public void Redact_HidesThePasscodeOfAnOpeningFrameOnly(string text, string expected)
    {
        Assert.AreEqual(expected, StompRedactor.Redact(text));
    }
}
