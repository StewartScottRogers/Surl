using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// The one-second write deadline (ADR-0006, section 5) of a <c>413 RequestBodyTooLarge</c> that
/// closes the connection because the request's body was left unread, and the too-large answers
/// that follow a body read whole, which keep an HTTP/1.1 connection open.
/// </summary>
[TestClass]
public sealed class AzureTooLargeWriteDeadlineTests
{
    private const string DeadlineNote = "The 413 was not written within its 1-second write deadline; the connection is closed without it.";

    private const string BlockListHead = "<?xml version=\"1.0\" encoding=\"utf-8\"?><BlockList>";

    private const string ElevenBytes = "Content-Length: 11\r\n\r\n";

    private const string ElevenChunkedBytes = "Transfer-Encoding: chunked\r\n\r\nb\r\nhello world\r\n0\r\n\r\n";

    [TestMethod]
    [DataRow("az", "PUT /photos/a.txt", "x-ms-blob-type: BlockBlob\r\n" + ElevenBytes, DisplayName = "Put Blob announced past the limit")]
    [DataRow("az", "PUT /photos/a.txt", "x-ms-blob-type: BlockBlob\r\n" + ElevenChunkedBytes, DisplayName = "chunked Put Blob cut at the limit")]
    [DataRow("az", "PUT /photos/a.txt?comp=block&blockid=QUFB", ElevenBytes, DisplayName = "Put Block announced past the limit")]
    [DataRow("abfs", "PATCH /photos/a.txt?action=append&position=0", ElevenBytes, DisplayName = "Data Lake append announced past the limit")]
    public async Task ServeAsync_TooLargeAnswerNeverRead_IsGivenUpAfterOneSecondWithoutAnAbort(string scheme, string requestLine, string rest)
    {
        var harness = Writable(maxUploadBytes: 10);
        harness.WriteFile("photos/a.txt", string.Empty);
        harness.Scheme = scheme;
        var bearer = string.Concat(AzureServerHarness.Bearer.Select(field => field + "\r\n"));
        var connection = new UnitTestWriteStallingConnection(
            new InMemoryConnection([Encoding.ASCII.GetBytes($"{requestLine} HTTP/1.1\r\nHost: h\r\n{bearer}{rest}")], peerHalfClosesWhenExhausted: false));
        var limits = ExchangeLimits.Default with { MaxUploadBytes = 10 };

        var serving = harness.Server.ServeAsync(connection, harness.Context(limits));
        await connection.WriteStalled;
        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(999));
        var servedBeforeTheDeadline = serving.IsCompleted;
        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.IsFalse(servedBeforeTheDeadline);
        Assert.IsFalse(connection.Aborted);
        Assert.Contains(DeadlineNote, harness.Log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_PutBlockListPastTheLimit_KeepsTheConnectionOpen()
    {
        var harness = Writable(maxUploadBytes: 6);
        await PutBlockAsync(harness, "QUFB", "one ");
        var list = $"{BlockListHead}<Latest>QUFB</Latest><Latest>QUFB</Latest></BlockList>";

        var response = await SendKeptAliveAsync(harness, "PUT /photos/big.bin?comp=blocklist", list);

        AssertTooLargeKeptOpen(response);
    }

    [TestMethod]
    public async Task ServeAsync_BlocksTogetherPastTheLimit_KeepTheConnectionOpen()
    {
        var harness = Writable(maxUploadBytes: 6);
        await PutBlockAsync(harness, "QUFB", "one ");

        var response = await SendKeptAliveAsync(harness, "PUT /photos/big.bin?comp=block&blockid=QkJC", "two ");

        AssertTooLargeKeptOpen(response);
    }

    [TestMethod]
    public async Task ServeAsync_AppendEndingPastTheLimit_KeepsTheConnectionOpen()
    {
        var harness = Writable(maxUploadBytes: 6);
        harness.WriteFile("photos/a.txt", string.Empty);
        harness.ServingDataLake();

        var response = await SendKeptAliveAsync(harness, "PATCH /photos/a.txt?action=append&position=4", "two ");

        AssertTooLargeKeptOpen(response);
    }

    private static void AssertTooLargeKeptOpen(string response)
    {
        StringAssert.StartsWith(response, "HTTP/1.1 413 Content Too Large\r\n");
        StringAssert.Contains(response, "RequestBodyTooLarge");
        Assert.DoesNotContain("Connection:", response);
    }

    private static Task<string> PutBlockAsync(AzureServerHarness harness, string blockId, string body) =>
        harness.SendWithBearerAndBodyAsync("PUT", $"/photos/big.bin?comp=block&blockid={blockId}", body);

    // One HTTP/1.1 request with no Connection field, so the server decides whether it closes.
    private static Task<string> SendKeptAliveAsync(AzureServerHarness harness, string requestLine, string body) =>
        harness.SendRawAsync(
            $"{requestLine} HTTP/1.1\r\nHost: h\r\n{string.Concat(AzureServerHarness.Bearer.Select(field => field + "\r\n"))}Content-Length: {body.Length}\r\n\r\n{body}");

    private static AzureServerHarness Writable(long maxUploadBytes)
    {
        var harness = new AzureServerHarness(exposure: AzureServerHarness.Writable with { MaxUploadBytes = maxUploadBytes });
        harness.CreateFolder("photos");

        return harness;
    }
}
