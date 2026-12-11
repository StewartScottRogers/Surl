using System.Buffers;
using System.Text;

namespace Surl.HttpMessage;

/// <summary>
/// A request to a claimed path has its body written as <c>****</c> and the response to it too; a request to any other
/// path is logged as before (ADR-0182, amendment 38).
/// </summary>
[TestClass]
public sealed class HttpRequestHeadBytesRedactorClaimedPathTests
{
    private const string TokenHead = "POST /oauth2/token HTTP/1.1\r\nHost: h\r\n";

    private static bool ClaimsToken(string target) => target == "/oauth2/token";

    private static string Received(HttpRequestHeadBytesRedactor redactor, params string[] chunks)
    {
        var output = new ArrayBufferWriter<byte>();
        foreach (var chunk in chunks)
        {
            redactor.Redact(Encoding.Latin1.GetBytes(chunk), output);
        }

        redactor.Flush(output);

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static string Sent(HttpRequestHeadBytesRedactor redactor, string response)
    {
        var output = new ArrayBufferWriter<byte>();
        redactor.RedactSent(Encoding.Latin1.GetBytes(response), output);

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    [TestMethod]
    public void Redact_ContentLengthBodyOfAClaimedPath_IsWrittenAsStars()
    {
        var logged = Received(new HttpRequestHeadBytesRedactor(null, ClaimsToken), TokenHead + "Content-Length: 22\r\n\r\nclient_secret=planted1");

        Assert.AreEqual(TokenHead + "Content-Length: 22\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ABodyArrivingInPieces_IsWrittenAsOneMarker()
    {
        var logged = Received(new HttpRequestHeadBytesRedactor(null, ClaimsToken), TokenHead + "Content-Length: 6\r\n\r\nabc", "def");

        Assert.AreEqual(TokenHead + "Content-Length: 6\r\n\r\n****", logged);
    }

    [TestMethod]
    public void Redact_ChunkedBodyOfAClaimedPath_KeepsTheFramingAndStarsEachChunk()
    {
        var logged = Received(new HttpRequestHeadBytesRedactor(null, ClaimsToken), TokenHead + "Transfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n2\r\nde\r\n0\r\n\r\n");

        Assert.AreEqual(TokenHead + "Transfer-Encoding: chunked\r\n\r\n3\r\n****\r\n2\r\n****\r\n0\r\n\r\n", logged);
    }

    [TestMethod]
    public void Redact_BodyOfAnUnclaimedPath_IsLoggedAsBefore()
    {
        var request = "POST /other HTTP/1.1\r\nContent-Length: 6\r\n\r\nabcdef";

        Assert.AreEqual(request, Received(new HttpRequestHeadBytesRedactor(null, ClaimsToken), request));
    }

    [TestMethod]
    public void Redact_ClaimedRequestThenUnclaimedOneOnTheSameConnection_WithholdsOnlyTheFirstBody()
    {
        var logged = Received(
            new HttpRequestHeadBytesRedactor(null, ClaimsToken),
            TokenHead + "Content-Length: 3\r\n\r\nabcPOST /other HTTP/1.1\r\nContent-Length: 3\r\n\r\nxyz");

        StringAssert.Contains(logged, "\r\n\r\n****POST /other");
        StringAssert.EndsWith(logged, "\r\n\r\nxyz");
    }

    [TestMethod]
    public void Redact_WithNoClaimingFunction_EveryBodyIsLoggedAsBefore()
    {
        var request = TokenHead + "Content-Length: 3\r\n\r\nabc";

        Assert.AreEqual(request, Received(new HttpRequestHeadBytesRedactor(), request));
    }

    [TestMethod]
    public void Redact_ARequestLineWithNoTarget_ClaimsNothing()
    {
        var request = "GARBAGE\r\nContent-Length: 3\r\n\r\nabc";

        Assert.AreEqual(request, Received(new HttpRequestHeadBytesRedactor(null, ClaimsToken), request));
    }

    [TestMethod]
    public void RedactSent_ResponseToAClaimedRequest_WithholdsItsBody()
    {
        var redactor = new HttpRequestHeadBytesRedactor(null, ClaimsToken);
        Received(redactor, TokenHead + "Content-Length: 1\r\n\r\nx");

        var logged = Sent(redactor, "HTTP/1.1 200 OK\r\nContent-Length: 22\r\n\r\n{\"access_token\":\"abc\"}");

        Assert.AreEqual("HTTP/1.1 200 OK\r\nContent-Length: 22\r\n\r\n****", logged);
    }

    [TestMethod]
    public void RedactSent_ResponseToAHeadRequestForAClaimedPath_HasNoBody()
    {
        var redactor = new HttpRequestHeadBytesRedactor(null, ClaimsToken);
        Received(redactor, "HEAD /oauth2/token HTTP/1.1\r\n\r\n");

        var logged = Sent(redactor, "HTTP/1.1 405 Method Not Allowed\r\nContent-Length: 20\r\n\r\n");

        Assert.AreEqual("HTTP/1.1 405 Method Not Allowed\r\nContent-Length: 20\r\n\r\n", logged);
    }

    [TestMethod]
    public void RedactSent_WithNoClaimingFunction_WritesWhatWasSent()
    {
        var response = "HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nabc";

        Assert.AreEqual(response, Sent(new HttpRequestHeadBytesRedactor(), response));
    }

    [TestMethod]
    public void RedactSent_ANullOutput_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpRequestHeadBytesRedactor().RedactSent([], null!));
}
