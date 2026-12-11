using System.Buffers;
using System.Text;

namespace Surl.HttpMessage;

/// <summary>
/// The response side of a claimed path: the body of the response to a claimed request is written as <c>****</c> and
/// every other response is written as sent, however the responses are framed (ADR-0182, amendment 38).
/// </summary>
[TestClass]
public sealed class HttpResponseBodyWithholderTests
{
    private static string Redact(HttpResponseBodyWithholder withholder, params string[] chunks)
    {
        var output = new ArrayBufferWriter<byte>();
        foreach (var chunk in chunks)
        {
            withholder.Redact(Encoding.Latin1.GetBytes(chunk), output);
        }

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static HttpResponseBodyWithholder Expecting(params (bool Withhold, bool IsHead)[] responses)
    {
        var withholder = new HttpResponseBodyWithholder();
        foreach (var (withhold, isHead) in responses)
        {
            withholder.ExpectResponse(withhold, isHead);
        }

        return withholder;
    }

    [TestMethod]
    public void Redact_ContentLengthBodyOfAClaimedRequest_IsWrittenAsStars()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\ntok-12345");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ABodyArrivingInManyChunks_IsWrittenAsOneMarker()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 200 OK\r\nContent-Le", "ngth: 6\r\n\r", "\nabc", "def");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 6\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ABodyOfAnUnclaimedRequest_IsWrittenAsSent()
    {
        var response = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\nhello";

        Assert.AreEqual(response, Redact(Expecting((false, false)), response));
    }

    [TestMethod]
    public void Redact_ClaimedResponseThenUnclaimedOneOnTheSameConnection_WithholdsOnlyTheFirstBody()
    {
        var logged = Redact(
            Expecting((true, false), (false, false)),
            "HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nsecHTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\n****HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok", logged);
    }

    [TestMethod]
    public void Redact_UnclaimedResponseThenClaimedOne_WithholdsOnlyTheSecondBody()
    {
        var logged = Redact(
            Expecting((false, false), (true, false)),
            "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nokHTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nsec");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nokHTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ChunkedBodyOfAClaimedRequest_KeepsTheFramingAndStarsEachChunk()
    {
        var logged = Redact(
            Expecting((true, false)),
            "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nsec\r\n4;x=1\r\nrets\r\n0\r\nX-Trailer: t\r\n\r\n");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\n****\r\n4;x=1\r\n****\r\n0\r\nX-Trailer: t\r\n\r\n", logged);
    }

    [TestMethod]
    public void Redact_ChunkedBodyFollowedByAnotherResponse_FindsTheNextHead()
    {
        var logged = Redact(
            Expecting((false, false), (true, false)),
            "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\nA\r\n0123456789\r\n0\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nsec");

        StringAssert.EndsWith(logged, "Content-Length: 3\r\n\r\n****");
        StringAssert.Contains(logged, "0123456789");
    }

    [TestMethod]
    public void Redact_BodyWithNoFramingOfAClaimedRequest_IsWithheldToTheEnd()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.0 200 OK\r\n\r\nsecret", " and more");

        Assert.AreEqual("HTTP/1.0 200 OK\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_BodyWithNoFramingOfAnUnclaimedRequest_IsWrittenAsSent()
    {
        var logged = Redact(Expecting((false, false)), "HTTP/1.0 200 OK\r\n\r\nhello", " there");

        Assert.AreEqual("HTTP/1.0 200 OK\r\n\r\nhello there", logged);
    }

    [TestMethod]
    public void Redact_AnswerToAHeadRequest_HasNoBodyToCountAndTheNextHeadIsFound()
    {
        var logged = Redact(
            Expecting((true, true), (true, false)),
            "HTTP/1.1 200 OK\r\nContent-Length: 40\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nab");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 40\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\n****", logged);
    }

    [TestMethod]
    [DataRow("204 No Content")]
    [DataRow("304 Not Modified")]
    public void Redact_StatusWithNoBody_HasNoBodyToCount(string status)
    {
        var logged = Redact(Expecting((true, false), (true, false)), $"HTTP/1.1 {status}\r\nContent-Length: 40\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 1\r\n\r\nx");

        StringAssert.EndsWith(logged, "\r\n\r\n****");
    }

    [TestMethod]
    public void Redact_InterimResponse_DoesNotUseUpTheExpectedResponse()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nsec");

        Assert.AreEqual("HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_SwitchingProtocols_IsFollowedByBytesWrittenAsSent()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 101 Switching Protocols\r\n\r\n\u0001\u0002binary");

        Assert.AreEqual("HTTP/1.1 101 Switching Protocols\r\n\r\n\u0001\u0002binary", logged);
    }

    [TestMethod]
    public void Redact_ResponseWithNoExpectedRequest_IsWrittenAsSent()
    {
        var response = "HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nabc";

        Assert.AreEqual(response, Redact(new HttpResponseBodyWithholder(), response));
    }

    [TestMethod]
    public void Redact_ZeroLengthBody_HasNoBodyAndTheNextHeadIsFound()
    {
        var logged = Redact(Expecting((true, false), (true, false)), "HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\nHTTP/1.1 200 OK\r\nContent-Length: 1\r\n\r\nx");

        StringAssert.EndsWith(logged, "\r\n\r\n****");
        StringAssert.StartsWith(logged, "HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\nHTTP/1.1");
    }

    [TestMethod]
    public void Redact_BadFramingFieldsAndLines_AreReadAsNoFramingAndTheLinesAreKept()
    {
        var logged = Redact(
            Expecting((true, false)),
            "garbage\r\nContent-Length: -4\r\nno-colon-line\r\n: empty-name\r\nX: y\r\n\r\nbody");

        Assert.AreEqual("garbage\r\nContent-Length: -4\r\nno-colon-line\r\n: empty-name\r\nX: y\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ABlankLineBeforeAnyHeadLine_IsIgnored()
    {
        var logged = Redact(Expecting((true, false)), "\r\nHTTP/1.1 200 OK\r\nContent-Length: 1\r\n\r\nx");

        Assert.AreEqual("\r\nHTTP/1.1 200 OK\r\nContent-Length: 1\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_BareLineFeedLines_AreFramedToo()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 200 OK\nContent-Length: 2\n\nab");

        Assert.AreEqual("HTTP/1.1 200 OK\nContent-Length: 2\n\n****", logged);
    }

    [TestMethod]
    public void Redact_ChunkSizeWithAnExtensionAndUppercaseHex_IsRead()
    {
        var logged = Redact(Expecting((true, false)), "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\nB;ext=1\r\n01234567890\r\n0\r\n\r\n");

        StringAssert.Contains(logged, "B;ext=1\r\n****\r\n0\r\n\r\n");
    }

    [TestMethod]
    public void Redact_AHeadLineLongerThanTheKeptLimit_IsStillWrittenWhole()
    {
        var longValue = new string('v', 9000);
        var response = $"HTTP/1.1 200 OK\r\nX-Long: {longValue}\r\nContent-Length: 1\r\n\r\nx";

        var logged = Redact(Expecting((false, false)), response);

        Assert.AreEqual(response, logged);
    }

    [TestMethod]
    public void Redact_ChunkSizeLineWithManyDigits_DoesNotOverflow()
    {
        var logged = Redact(Expecting((false, false)), "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\nFFFFFFFFFFFFFFFFFFFF\r\nabc");

        StringAssert.EndsWith(logged, "abc");
    }
}
