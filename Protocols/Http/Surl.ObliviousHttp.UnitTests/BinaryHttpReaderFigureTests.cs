namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class BinaryHttpReaderFigureTests
{
    private static readonly string[] ExpectedFieldNames = ["user-agent", "host", "accept-language"];
    private static readonly string[] ExpectedFieldValues =
    [
        "curl/7.16.3 libcurl/7.16.3 OpenSSL/0.9.7l zlib/1.2.3",
        "www.example.com",
        "en, mi",
    ];

    [TestMethod]
    public void ReadRequest_Figure8_IsTheSection5Request()
    {
        var decoding = BinaryHttpReader.ReadRequest(Rfc9292Figures.Bytes(Rfc9292Figures.Figure8KnownLengthRequest));

        AssertIsSection5Request(decoding);
    }

    [TestMethod]
    public void ReadRequest_Figure9_IsTheSameRequestWithPadding()
    {
        var decoding = BinaryHttpReader.ReadRequest(Rfc9292Figures.Bytes(Rfc9292Figures.Figure9IndeterminateLengthRequest));

        AssertIsSection5Request(decoding);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void ReadRequest_Figure8WithItsEmptyTrailingPartsOmitted_IsTheSameRequest(int bytesRemoved)
    {
        var figure = Rfc9292Figures.Bytes(Rfc9292Figures.Figure8KnownLengthRequest);

        AssertIsSection5Request(BinaryHttpReader.ReadRequest(figure.AsSpan(0, figure.Length - bytesRemoved)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(12)]
    public void ReadRequest_Figure9WithUpToTwelveBytesRemoved_IsTheSameRequest(int bytesRemoved)
    {
        var figure = Rfc9292Figures.Bytes(Rfc9292Figures.Figure9IndeterminateLengthRequest);

        AssertIsSection5Request(BinaryHttpReader.ReadRequest(figure.AsSpan(0, figure.Length - bytesRemoved)));
    }

    [TestMethod]
    public void ReadRequest_Figure9WithThirteenBytesRemoved_IsTruncated()
    {
        var figure = Rfc9292Figures.Bytes(Rfc9292Figures.Figure9IndeterminateLengthRequest);

        var decoding = BinaryHttpReader.ReadRequest(figure.AsSpan(0, figure.Length - 13));

        Assert.AreEqual(BinaryHttpMalformation.Truncated, decoding.Malformation);
    }

    [TestMethod]
    public void ReadRequest_Figure8CutAnywhereBeforeItsOptionalEnd_IsTruncatedAndNeverThrows()
    {
        var figure = Rfc9292Figures.Bytes(Rfc9292Figures.Figure8KnownLengthRequest);

        const int endOfControlData = 23;
        for (var length = 0; length < figure.Length - 2; length++)
        {
            var decoding = BinaryHttpReader.ReadRequest(figure.AsSpan(0, length));

            if (length == endOfControlData)
            {
                // RFC 9458 Appendix A's request ends right after its control data, so that cut is a request with no fields.
                Assert.IsTrue(decoding.IsWellFormed);
                continue;
            }

            Assert.AreEqual(BinaryHttpMalformation.Truncated, decoding.Malformation, $"cut at {length}");
            Assert.IsNull(decoding.Message);
            Assert.IsFalse(decoding.IsWellFormed);
        }
    }

    [TestMethod]
    public void ReadRequest_Figure9CutInsideItsHeaderSection_IsTruncatedAndNeverThrows()
    {
        var figure = Rfc9292Figures.Bytes(Rfc9292Figures.Figure9IndeterminateLengthRequest);

        for (var length = 0; length < figure.Length - 12; length++)
        {
            var decoding = BinaryHttpReader.ReadRequest(figure.AsSpan(0, length));

            Assert.AreEqual(BinaryHttpMalformation.Truncated, decoding.Malformation, $"cut at {length}");
        }
    }

    private static void AssertIsSection5Request(BinaryHttpDecoding<BinaryHttpRequest> decoding)
    {
        Assert.AreEqual(BinaryHttpMalformation.None, decoding.Malformation);
        Assert.IsTrue(decoding.IsWellFormed);
        var request = decoding.Message!;
        Assert.AreEqual("GET", request.Method);
        Assert.AreEqual("https", request.Scheme);
        Assert.AreEqual(string.Empty, request.Authority);
        Assert.AreEqual("/hello.txt", request.Path);
        CollectionAssert.AreEqual(ExpectedFieldNames, request.Fields.Select(field => field.Name).ToArray());
        CollectionAssert.AreEqual(ExpectedFieldValues, request.Fields.Select(field => field.Value).ToArray());
        Assert.IsTrue(request.Content.IsEmpty);
        Assert.IsEmpty(request.Trailers);
    }
}
