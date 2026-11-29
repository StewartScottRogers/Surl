using System.Text.RegularExpressions;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.GoogleCloudStorage.GcsUploadRequests;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// The write of a too-large answer (ADR-0006, section 5): it is written within one second on the
/// exchange's clock. When the request announced a body, the answer also closes the connection; with no
/// body announced, the connection stays open as the request asks.
/// </summary>
[TestClass]
public sealed class GcsReplyTests
{
    private const string Head = $"Host: 127.0.0.1:4443\r\n{GcsServerHarness.BearerField}\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("PUT /photos/a.txt", DisplayName = "PUT Object")]
    [DataRow("PUT /photos/a.txt?partNumber=1&uploadId=none", DisplayName = "multipart part")]
    public async Task ServeAsync_XmlUploadAnnouncedPastMaxFilesizeToAStalledClient_EndsAtOneSecond(string requestLine)
    {
        await AssertEndsAtOneSecondAsync($"{requestLine} HTTP/1.1\r\n{Head}Content-Length: 11\r\n\r\nhello world", 400);
    }

    [TestMethod]
    [DataRow("media&name=b.txt", DisplayName = "media")]
    [DataRow("multipart", DisplayName = "multipart")]
    public async Task ServeAsync_JsonInsertAnnouncedPastMaxFilesizeToAStalledClient_EndsAtOneSecond(string uploadType)
    {
        await AssertEndsAtOneSecondAsync(
            $"POST /upload/storage/v1/b/photos/o?uploadType={uploadType} HTTP/1.1\r\n{Head}Content-Type: multipart/related; boundary=xyz\r\nContent-Length: 11\r\n\r\nhello world",
            413);
    }

    [TestMethod]
    public async Task ServeAsync_XmlStatusCheckDeclaringATotalPastMaxFilesize_KeepsTheConnectionOpen()
    {
        var harness = LimitedHarness();
        var uploadId = await StartSessionAsync(harness, "/photos/a.txt");

        var response = await harness.SendRawAsync(
            $"PUT /photos/a.txt?upload_id={uploadId} HTTP/1.1\r\n{Head}Content-Range: bytes */11\r\nContent-Length: 0\r\n\r\n"
            + $"GET /photos/none HTTP/1.1\r\n{Head}Connection: close\r\n\r\n");

        var tooLarge = GcsServerHarness.ExpectedError("400 Bad Request", "EntityTooLarge", "Your proposed upload exceeds the maximum allowed object size.")
            .Replace("Connection: close\r\n", string.Empty, StringComparison.Ordinal);
        StringAssert.StartsWith(response, tooLarge + "HTTP/1.1 404 Not Found\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_JsonResumableOpeningDeclaringATotalPastMaxFilesize_KeepsTheConnectionOpen()
    {
        var harness = LimitedHarness();

        var response = await harness.SendRawAsync(
            $"POST /upload/storage/v1/b/photos/o?uploadType=resumable&name=b.txt HTTP/1.1\r\n{Head}X-Upload-Content-Length: 11\r\nContent-Length: 0\r\n\r\n"
            + $"GET /storage/v1/b/photos/o/none HTTP/1.1\r\n{Head}Connection: close\r\n\r\n");

        var tooLarge = GcsJsonServer.JsonError("413 Payload Too Large", "Payload too large.", "uploadTooLarge")
            .Replace("Connection: close\r\n", string.Empty, StringComparison.Ordinal);
        StringAssert.StartsWith(response, tooLarge + "HTTP/1.1 404 Not Found\r\n");
    }

    [TestMethod]
    public async Task ServeAsync_XmlStatusCheckPastMaxFilesizeToAStalledClient_EndsAtOneSecond()
    {
        var harness = LimitedHarness();
        var uploadId = await StartSessionAsync(harness, "/photos/a.txt");

        await AssertEndsAtOneSecondAsync(
            harness,
            $"PUT /photos/a.txt?upload_id={uploadId} HTTP/1.1\r\n{Head}Content-Range: bytes */11\r\nContent-Length: 0\r\n\r\n",
            400);
    }

    [TestMethod]
    public async Task ServeAsync_JsonResumableOpeningPastMaxFilesizeToAStalledClient_EndsAtOneSecond()
    {
        await AssertEndsAtOneSecondAsync(
            $"POST /upload/storage/v1/b/photos/o?uploadType=resumable&name=b.txt HTTP/1.1\r\n{Head}X-Upload-Content-Length: 11\r\nContent-Length: 0\r\n\r\n",
            413);
    }

    [TestMethod]
    public async Task ServeAsync_JsonStatusCheckPastMaxFilesizeToAStalledClient_EndsAtOneSecond()
    {
        var harness = LimitedHarness();
        var opened = await harness.SendWithBearerAndBodyAsync("POST", "/upload/storage/v1/b/photos/o?uploadType=resumable&name=b.txt", string.Empty);
        var uploadId = Regex.Match(opened, "upload_id=([0-9a-f]{32})\r\n").Groups[1].Value;

        await AssertEndsAtOneSecondAsync(
            harness,
            $"PUT /upload/storage/v1/b/photos/o?uploadType=resumable&upload_id={uploadId} HTTP/1.1\r\n{Head}Content-Range: bytes */11\r\nContent-Length: 0\r\n\r\n",
            413);
    }

    [TestMethod]
    [DataRow("copyTo", DisplayName = "copyTo")]
    [DataRow("rewriteTo", DisplayName = "rewriteTo")]
    public async Task ServeAsync_JsonBodylessCopyPastMaxFilesizeToAStalledClient_EndsAtOneSecond(string method)
    {
        var harness = LimitedHarness();
        harness.WriteFile("photos/a.txt", "hello world");

        await AssertEndsAtOneSecondAsync(
            harness,
            $"POST /storage/v1/b/photos/o/a.txt/{method}/b/photos/o/b.txt HTTP/1.1\r\n{Head}\r\n",
            413);
    }

    [TestMethod]
    public async Task ServeAsync_HeadAnsweredEntityTooLargeByAFaultToAStalledClient_EndsAtOneSecond()
    {
        var harness = LimitedHarness();
        harness.Faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Scheme = "gs", Reply = "400 EntityTooLarge" });

        await AssertEndsAtOneSecondAsync(harness, $"HEAD /photos/a.txt HTTP/1.1\r\n{Head}\r\n", 400);
    }

    private static GcsServerHarness LimitedHarness()
    {
        var harness = new GcsServerHarness(exposure: GcsServerHarness.Writable with { MaxUploadBytes = 4 });
        harness.CreateFolder("photos");

        return harness;
    }

    private Task AssertEndsAtOneSecondAsync(string request, int status) =>
        AssertEndsAtOneSecondAsync(LimitedHarness(), request, status);

    private async Task AssertEndsAtOneSecondAsync(GcsServerHarness harness, string request, int status)
    {
        var clock = new ManualTimeProvider(GcsServerHarness.Now);
        harness.ExchangeClock = clock;
        var connection = new UnitTestStalledWriteConnection(request);
        var serving = harness.Server.ServeAsync(connection, harness.Context());
        await connection.FirstWriteStarted.WaitAsync(TestContext.CancellationToken);

        clock.Advance(TimeSpan.FromMilliseconds(999));
        var completedEarly = serving.IsCompleted;
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.IsFalse(completedEarly);
        Assert.IsFalse(connection.Aborted);
        Assert.IsFalse(connection.WritesCompleted, "The close is left to the engine's dispose.");
        Assert.Contains($"The {status} was not written within its 1-second write deadline; the connection is closed without it.", harness.Log.Notes);
    }
}
