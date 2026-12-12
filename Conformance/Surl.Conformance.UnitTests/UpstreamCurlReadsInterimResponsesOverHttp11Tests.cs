using System.Text;

namespace Surl.Conformance;

/// <summary>
/// What pinned upstream curl 8.21.0 did when the recorder fed it interim (1xx) responses before a final one over
/// HTTP/1.1 (RFC 9110 section 15.2; BL-2824). The files under <c>Fixtures/http1-interim-*</c> were recorded with
/// <c>Record-CurlExchange.ps1 -InterimResponse</c> (Fixtures/README.md). With <c>-i</c> curl prints every head it
/// reads, so its standard output is the interim heads as fed, then the final head and the body; the exit code is 0.
/// <c>Http1AnswerWriterTests</c> in <c>Surl.HttpServing.UnitTests</c> pins the bytes <c>Http1AnswerWriter</c> writes
/// to the same text. No network is used.
/// </summary>
[TestClass]
public sealed class UpstreamCurlReadsInterimResponsesOverHttp11Tests
{
    private const string FinalAnswer = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\nhello";

    private const string Interim104 =
        "HTTP/1.1 104 Upload Resumption Supported\r\nUpload-Draft-Interop-Version: 6\r\n\r\n";

    private const string Interim103 = "HTTP/1.1 103 Early Hints\r\nLink: </style.css>; rel=preload\r\n\r\n";

    [TestMethod]
    [DataRow("http1-interim-104", Interim104)]
    [DataRow("http1-interim-103-104", Interim103 + Interim104)]
    public void RecordedCurl_ExitedZeroAndPrintedEachInterimHeadThenTheFinalAnswer(string fixture, string interimHeads)
    {
        Assert.AreEqual("0", ReadFixture(fixture, "exitcode.txt").Trim());
        Assert.AreEqual(string.Empty, ReadFixture(fixture, "stderr.txt"));
        Assert.AreEqual(interimHeads + FinalAnswer, ReadFixture(fixture, "stdout.bin"));
    }

    private static string ReadFixture(string fixture, string file)
    {
        using var stream = typeof(UpstreamCurlReadsInterimResponsesOverHttp11Tests).Assembly
            .GetManifestResourceStream($"Fixtures/{fixture}/{file}")
            ?? throw new InvalidOperationException($"Fixture {fixture}/{file} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.Latin1);

        return reader.ReadToEnd();
    }
}
