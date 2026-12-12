using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2727 (ADR-0221): SurlServerOptions.ResumableUploads turns on tus 1.0.0 uploads. The tus 1.0.0 Core Protocol and Creation
// extension (https://tus.io/protocols/resumable-upload, read 2026-12-12): POST creates (201 with Location), HEAD reports Upload-Offset,
// PATCH with application/offset+octet-stream appends and answers 204 with the new Upload-Offset.
public sealed partial class SurlServerTests
{
    private static readonly byte[] UploadBytes = "0123456789"u8.ToArray();

    private static string TusRequestText(string method, string path, string headers = "", string body = "") =>
        $"{method} {path} HTTP/1.1\r\nHost: x\r\nTus-Resumable: 1.0.0\r\n{headers}Content-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";

    private static string TusPatchText(string path, int offset, string body) =>
        TusRequestText("PATCH", path, $"Content-Type: application/offset+octet-stream\r\nUpload-Offset: {offset}\r\n", body);

    private static string HeaderOf(string reply, string name)
    {
        var line = reply.Split("\r\n").Single(candidate => candidate.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));
        return line[(name.Length + 1)..].Trim();
    }

    private static SurlServerOptions ResumableUploadOptions()
    {
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.AllowUploads = true;
        options.ResumableUploads = true;
        options.RecordExchanges = true;
        return options;
    }

    [TestMethod]
    public async Task StartAsync_ResumableUploads_ATusUploadInTwoPatchesShowsItsOffsetAndLandsWholeInTheStore()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ResumableUploadOptions(), seams.Host, TestContext.CancellationToken);

        var created = await ServeAsync(seams, "http", TusRequestText("POST", "/report.bin", "Upload-Length: 10\r\n"));
        var location = HeaderOf(created, "Location");
        var first = await ServeAsync(seams, "http", TusPatchText(location, 0, "0123"));
        var head = await ServeAsync(seams, "http", TusRequestText("HEAD", location));
        var second = await ServeAsync(seams, "http", TusPatchText(location, 4, "456789"));
        var file = await server.Files.ReadAsync("/report.bin", TestContext.CancellationToken);

        StringAssert.StartsWith(created, "HTTP/1.1 201 ");
        StringAssert.StartsWith(location, "/.surl-uploads/");
        StringAssert.StartsWith(first, "HTTP/1.1 204 ");
        Assert.AreEqual("4", HeaderOf(first, "Upload-Offset"));
        Assert.AreEqual("4", HeaderOf(head, "Upload-Offset"));
        Assert.AreEqual("10", HeaderOf(head, "Upload-Length"));
        StringAssert.StartsWith(second, "HTTP/1.1 204 ");
        Assert.AreEqual("10", HeaderOf(second, "Upload-Offset"));
        CollectionAssert.AreEqual(UploadBytes, file.Bytes.ToArray());
    }

    [TestMethod]
    public async Task StartAsync_ResumableUploadsWithABrokenPatch_KeepsTheBytesThatArrivedAndAResumedPatchCompletesTheFile()
    {
        var seams = new ApiTestSeams();
        var options = ResumableUploadOptions();
        options.Faults.Add(SurlFault.DropConnection() with { AfterReceivedBytes = 4, Command = "PATCH", Times = 1 });
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var created = await ServeAsync(seams, "http", TusRequestText("POST", "/report.bin", "Upload-Length: 10\r\n"));
        var location = HeaderOf(created, "Location");

        var broken = await ServeAsync(seams, "http", TusPatchText(location, 0, "0123456789"));
        var applied = (FaultAppliedEvent)await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.FaultApplied }, ExchangeTimeLimit, TestContext.CancellationToken);
        var head = await ServeAsync(seams, "http", TusRequestText("HEAD", location));
        var resumed = await ServeAsync(seams, "http", TusPatchText(location, int.Parse(HeaderOf(head, "Upload-Offset")), "456789"));
        var file = await server.Files.ReadAsync("/report.bin", TestContext.CancellationToken);
        var methods = server.Exchanges.Select(exchange => Encoding.ASCII.GetString(exchange.Received).Split(' ')[0]);

        Assert.AreEqual("", broken);
        Assert.AreEqual(FaultKind.Drop, applied.Kind);
        Assert.AreEqual("4", HeaderOf(head, "Upload-Offset"));
        StringAssert.StartsWith(resumed, "HTTP/1.1 204 ");
        CollectionAssert.AreEqual(UploadBytes, file.Bytes.ToArray());
        CollectionAssert.AreEqual(new[] { "POST", "PATCH", "HEAD", "PATCH" }, methods.ToArray());
    }

    [TestMethod]
    public async Task StartAsync_WithoutResumableUploads_AnswersATusCreationNotAllowedAndHoldsNoUploadsStore()
    {
        var seams = new ApiTestSeams();
        var options = ResumableUploadOptions();
        options.ResumableUploads = false;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", TusRequestText("POST", "/report.bin", "Upload-Length: 10\r\n"));

        StringAssert.StartsWith(reply, "HTTP/1.1 405 ");
        Assert.IsFalse(server.DescribeStores().Any(description => description.Store.Text == "uploads"));
    }

    [TestMethod]
    public async Task StartAsync_ResumableUploads_HoldsAnUploadsStoreWhoseListIsReachableThroughRunStoreOperation()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ResumableUploadOptions(), seams.Host, TestContext.CancellationToken);
        await ServeAsync(seams, "http", TusRequestText("POST", "/report.bin", "Upload-Length: 10\r\n"));

        var listed = await server.RunStoreOperationAsync(
            new StoreName("uploads"), "list_uploads", new Dictionary<string, StoreArgumentValue>(), TestContext.CancellationToken);

        StringAssert.Contains(listed.Json.GetRawText(), "/report.bin");
    }

    [TestMethod]
    public async Task StartAsync_ResumableUploadsWithoutAllowUploads_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ResumableUploadOptions();
        options.AllowUploads = false;

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.ResumableUploads));
    }
}
