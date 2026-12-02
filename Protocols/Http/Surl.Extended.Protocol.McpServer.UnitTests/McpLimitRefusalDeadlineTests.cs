using System.Text;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.McpServer.McpHttpHarness;

namespace Surl.Extended.Protocol.McpServer;

/// <summary>
/// The <c>413</c> that refuses a request body for passing the message or upload limit has one second on the
/// exchange's clock to be written, and given up on, the connection ends without an abort (ADR-0006,
/// section 5). The write is <c>Http1ConnectionServer</c>'s, reached through <see cref="McpProtocolServer"/>.
/// </summary>
[TestClass]
public sealed class McpLimitRefusalDeadlineTests
{
    private static readonly TimeSpan JustBeforeTheDeadline = TimeSpan.FromMilliseconds(999);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_BodyAnnouncedPastTheMessageLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort()
    {
        var request = $"POST /mcp HTTP/1.1\r\nHost: {Host}\r\n{BearerField}\r\n{AcceptField}\r\n{JsonField}\r\nContent-Length: {InitializeMessage.Length}\r\n\r\n{InitializeMessage}";

        await AssertGivenUpOnAfterOneSecondAsync(request, ExchangeLimits.Default with { MaxMessageBytes = 10 });
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedBodyPastTheMessageLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort()
    {
        await AssertGivenUpOnAfterOneSecondAsync(ChunkedPost("0123456789AB"), ExchangeLimits.Default with { MaxMessageBytes = 10 });
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedBodyPastTheUploadLimitNeverWritten_EndsTheExchangeAfterOneSecondWithoutAbort()
    {
        await AssertGivenUpOnAfterOneSecondAsync(ChunkedPost("0123456789AB"), ExchangeLimits.Default with { MaxUploadBytes = 4 });
    }

    private async Task AssertGivenUpOnAfterOneSecondAsync(string request, ExchangeLimits limits)
    {
        var clock = new ManualTimeProvider();
        var harness = new McpHttpHarness { Limits = limits, ExchangeClock = clock };
        var connection = new UnitTestStalledWriteConnection(Encoding.UTF8.GetBytes(request));
        var serving = harness.Server.ServeAsync(connection, harness.Context());
        var refusalToken = await connection.Stalled.WaitAsync(TestContext.CancellationToken);

        clock.Advance(JustBeforeTheDeadline);
        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(refusalToken.IsCancellationRequested);

        clock.Advance(TimeSpan.FromSeconds(1) - JustBeforeTheDeadline);
        await serving.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsTrue(refusalToken.IsCancellationRequested);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains("The 413 was not written within its 1-second write deadline; the connection is closed without it.", harness.Log.Notes);
    }

    private static string ChunkedPost(string body) =>
        $"POST /mcp HTTP/1.1\r\nHost: {Host}\r\n{BearerField}\r\n{AcceptField}\r\n{JsonField}\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n"
        + $"{Encoding.UTF8.GetByteCount(body):x}\r\n{body}\r\n0\r\n\r\n";
}
