using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.S3;

/// <summary>
/// Every refusal for a passed limit (ADR-0006, section 5) has one second on the exchange's clock to be
/// written to a client that reads nothing, and given up on, the connection ends without an abort.
/// </summary>
[TestClass]
public sealed class S3LimitRefusalDeadlineTests
{
    private const string DeadlineNote = "The 400 was not written within its 1-second write deadline; the connection is closed without it.";

    [TestMethod]
    [DataRow("PUT /photos/a.txt HTTP/1.1\r\nHost: s3.test\r\nContent-Length: 11\r\n\r\nhello world", DisplayName = "PutObject announced past the limit")]
    [DataRow("PUT /photos/a.txt?partNumber=1&uploadId=0123456789abcdef0123456789abcdef HTTP/1.1\r\nHost: s3.test\r\nContent-Length: 11\r\n\r\nhello world", DisplayName = "UploadPart announced past the limit")]
    public async Task ServeAsync_EntityTooLargeNeverRead_IsGivenUpAfterOneSecondWithoutAnAbort(string request)
    {
        var harness = new S3ServerHarness(exposure: S3ServerHarness.Writable with { MaxUploadBytes = 10 });
        harness.CreateFolder("photos");

        await AssertGivenUpAfterOneSecondAsync(harness, request, ExchangeLimits.Default);
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastMaxRequestHeadNeverRead_IsGivenUpAfterOneSecondWithoutAnAbort()
    {
        var harness = new S3ServerHarness();
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 64 };

        await AssertGivenUpAfterOneSecondAsync(harness, $"GET /photos/a.txt HTTP/1.1\r\nHost: s3.test\r\nX-Padding: {new string('p', 100)}\r\n\r\n", limits);
    }

    // Serves the request to a client that reads nothing: the exchange ends at one second, not before.
    private static async Task AssertGivenUpAfterOneSecondAsync(S3ServerHarness harness, string request, ExchangeLimits limits)
    {
        var connection = new UnitTestWriteStallingConnection(
            new InMemoryConnection([Encoding.Latin1.GetBytes(request)], peerHalfClosesWhenExhausted: false));

        var serving = harness.Server.ServeAsync(connection, harness.Context(limits));
        await connection.WriteStalled.WaitAsync(TimeSpan.FromSeconds(30));
        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(999));
        var servedBeforeTheDeadline = serving.IsCompleted;
        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.IsFalse(servedBeforeTheDeadline);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains(DeadlineNote, harness.Log.Notes);
    }
}
