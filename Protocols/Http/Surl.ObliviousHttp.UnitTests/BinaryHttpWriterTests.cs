namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class BinaryHttpWriterTests
{
    private static readonly IReadOnlyList<BinaryHttpField> NoFields = [];

    [TestMethod]
    public void WriteRequest_Section5Request_IsFigure8ByteForByte()
    {
        var request = new BinaryHttpRequest(
            "GET",
            "https",
            string.Empty,
            "/hello.txt",
            [
                new BinaryHttpField("user-agent", "curl/7.16.3 libcurl/7.16.3 OpenSSL/0.9.7l zlib/1.2.3"),
                new BinaryHttpField("host", "www.example.com"),
                new BinaryHttpField("accept-language", "en, mi"),
            ],
            ReadOnlyMemory<byte>.Empty,
            NoFields);

        var bytes = BinaryHttpWriter.WriteRequest(request, BinaryHttpLengthKind.Known);

        CollectionAssert.AreEqual(Rfc9292Figures.Bytes(Rfc9292Figures.Figure8KnownLengthRequest), bytes);
    }

    [TestMethod]
    public void WriteResponse_ChunkedExampleAsKnownLength_IsFigure13ByteForByte()
    {
        var response = new BinaryHttpResponse(
            [],
            200,
            NoFields,
            System.Text.Encoding.ASCII.GetBytes("This content contains CRLF.\r\n"),
            [new BinaryHttpField("trailer", "text")]);

        var bytes = BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known);

        CollectionAssert.AreEqual(Rfc9292Figures.Bytes(Rfc9292Figures.Figure13KnownLengthResponse), bytes);
    }

    [TestMethod]
    public void WriteResponse_Section5ResponseWith102And103_IsFigure11ByteForByte()
    {
        var response = new BinaryHttpResponse(
            [
                new BinaryHttpInformationalResponse(102, [new BinaryHttpField("running", "\"sleep 15\"")]),
                new BinaryHttpInformationalResponse(
                    103,
                    [
                        new BinaryHttpField("link", "</style.css>; rel=preload; as=style"),
                        new BinaryHttpField("link", "</script.js>; rel=preload; as=script"),
                    ]),
            ],
            200,
            [
                new BinaryHttpField("date", "Mon, 27 Jul 2009 12:28:53 GMT"),
                new BinaryHttpField("server", "Apache"),
                new BinaryHttpField("last-modified", "Wed, 22 Jul 2009 19:15:56 GMT"),
                new BinaryHttpField("etag", "\"34aa387-d-1568eb00\""),
                new BinaryHttpField("accept-ranges", "bytes"),
                new BinaryHttpField("content-length", "51"),
                new BinaryHttpField("vary", "Accept-Encoding"),
                new BinaryHttpField("content-type", "text/plain"),
            ],
            System.Text.Encoding.ASCII.GetBytes("Hello World! My content includes a trailing CRLF.\r\n"),
            NoFields);

        var bytes = BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Indeterminate);

        CollectionAssert.AreEqual(Rfc9292Figures.Bytes(Rfc9292Figures.Figure11IndeterminateLengthResponse), bytes);
    }

    // Not an RFC example (section 5 shows no known-length response with an informational one): the bytes follow section 3.1's layout.
    [TestMethod]
    public void WriteResponse_KnownLengthWithAnInformationalResponse_FollowsSection31()
    {
        var response = new BinaryHttpResponse(
            [new BinaryHttpInformationalResponse(103, [new BinaryHttpField("link", "x")])],
            200,
            NoFields,
            System.Text.Encoding.ASCII.GetBytes("hi"),
            NoFields);

        var bytes = BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known);

        CollectionAssert.AreEqual(Hex.Bytes("01 4067 07 046c696e6b 0178 40c8 00 02 6869 00"), bytes);
    }

    [TestMethod]
    [DataRow(BinaryHttpLengthKind.Known)]
    [DataRow(BinaryHttpLengthKind.Indeterminate)]
    public void WriteRequest_ThenReadRequest_GivesTheRequestBack(BinaryHttpLengthKind kind)
    {
        var content = new byte[300];
        content.AsSpan().Fill(7);
        var request = new BinaryHttpRequest(
            "POST",
            "https",
            "example.test",
            "/submit?x=1",
            [new BinaryHttpField(":x-extension", "1"), new BinaryHttpField("content-type", "application/octet-stream"), new BinaryHttpField("a", string.Empty)],
            content,
            [new BinaryHttpField("checksum", "abc")]);

        var read = BinaryHttpReader.ReadRequest(BinaryHttpWriter.WriteRequest(request, kind)).Message!;

        Assert.AreEqual(request.Method, read.Method);
        Assert.AreEqual(request.Scheme, read.Scheme);
        Assert.AreEqual(request.Authority, read.Authority);
        Assert.AreEqual(request.Path, read.Path);
        CollectionAssert.AreEqual(request.Fields.ToArray(), read.Fields.ToArray());
        CollectionAssert.AreEqual(content, read.Content.ToArray());
        CollectionAssert.AreEqual(request.Trailers.ToArray(), read.Trailers.ToArray());
    }

    [TestMethod]
    public void WriteRequest_NoContentIndeterminate_WritesOnlyTheTerminators()
    {
        var request = new BinaryHttpRequest("GET", "https", string.Empty, "/", NoFields, ReadOnlyMemory<byte>.Empty, NoFields);

        var bytes = BinaryHttpWriter.WriteRequest(request, BinaryHttpLengthKind.Indeterminate);

        CollectionAssert.AreEqual(Hex.Bytes("02 03474554 056874747073 00 012f 00 00 00"), bytes);
    }

    [TestMethod]
    public void WriteRequest_InvalidMessage_ThrowsArgumentException()
    {
        var empty = ReadOnlyMemory<byte>.Empty;

        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteRequest(new BinaryHttpRequest(string.Empty, "https", string.Empty, "/", NoFields, empty, NoFields), BinaryHttpLengthKind.Known));
        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteRequest(new BinaryHttpRequest("GET", "https", string.Empty, "/Ā", NoFields, empty, NoFields), BinaryHttpLengthKind.Known));
        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteRequest(new BinaryHttpRequest("GET", "https", string.Empty, "/", [new BinaryHttpField("Upper", "x")], empty, NoFields), BinaryHttpLengthKind.Known));
        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteRequest(new BinaryHttpRequest("GET", "https", string.Empty, "/", NoFields, empty, [new BinaryHttpField(":x", "x")]), BinaryHttpLengthKind.Indeterminate));
        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteRequest(new BinaryHttpRequest("GET", "https", string.Empty, "/", [new BinaryHttpField("a", "xĀ")], empty, NoFields), BinaryHttpLengthKind.Known));
    }

    [TestMethod]
    [DataRow(99)]
    [DataRow(200)]
    public void WriteResponse_InformationalStatusOutside100To199_Throws(int status)
    {
        var response = new BinaryHttpResponse([new BinaryHttpInformationalResponse(status, NoFields)], 200, NoFields, ReadOnlyMemory<byte>.Empty, NoFields);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known));
    }

    [TestMethod]
    [DataRow(199)]
    [DataRow(600)]
    public void WriteResponse_FinalStatusOutside200To599_Throws(int status)
    {
        var response = new BinaryHttpResponse([], status, NoFields, ReadOnlyMemory<byte>.Empty, NoFields);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known));
    }

    [TestMethod]
    public void WriteResponse_InvalidField_ThrowsArgumentException()
    {
        var response = new BinaryHttpResponse([], 200, [new BinaryHttpField(":status", "200")], ReadOnlyMemory<byte>.Empty, NoFields);

        Assert.ThrowsExactly<ArgumentException>(() => BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known));
    }

    [TestMethod]
    public void Write_NoMessage_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BinaryHttpWriter.WriteRequest(null!, BinaryHttpLengthKind.Known));
        Assert.ThrowsExactly<ArgumentNullException>(() => BinaryHttpWriter.WriteResponse(null!, BinaryHttpLengthKind.Known));
    }
}
