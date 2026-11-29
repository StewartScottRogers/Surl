using System.Text;
using Surl.Content;
using H = Surl.Extended.Protocol.OciRegistry.OciRegistryServerHarness;

namespace Surl.Extended.Protocol.OciRegistry;

/// <summary>
/// The <c>413</c> answers to a blob or manifest past its size bound: each is written within one
/// second or given up on (ADR-0006, section 5), whether it closes the connection or keeps it
/// open, and one that keeps it open still does when written in time.
/// </summary>
[TestClass]
public sealed class OciSizeRefusalTests
{
    private static readonly TimeSpan RealTimeGuard = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ServeAsync_BlobPastMaxFilesizeToAStalledClient_GivesUpAfterOneSecondWithoutAborting()
    {
        var harness = AcceptingBlobsOfAtMost40Bytes();

        await AssertGivesUpAfterOneSecondAsync(
            harness,
            $"POST /v2/app/blobs/uploads/?digest={H.Sha256Of(new string('x', 50))}",
            $"Content-Length: 50\r\n\r\n{new string('x', 50)}");
    }

    [TestMethod]
    public async Task ServeAsync_ManifestAnnouncedPast4MiBToAStalledClient_GivesUpAfterOneSecondWithoutAborting() =>
        await AssertGivesUpAfterOneSecondAsync(
            H.AllowingUploads(),
            "PUT /v2/app/manifests/v1",
            $"Content-Type: {H.ManifestMediaType}\r\nContent-Length: {OciRepository.MaxManifestBytes + 1}\r\n\r\n");

    [TestMethod]
    public async Task ServeAsync_BlobPastMaxFilesize_ClosesTheConnection()
    {
        var harness = AcceptingBlobsOfAtMost40Bytes();

        var response = await harness.SendRawAsync(
            $"POST /v2/app/blobs/uploads/?digest={H.Sha256Of(new string('x', 50))} HTTP/1.1\r\nHost: registry.test\r\nContent-Length: 50\r\n\r\n{new string('x', 50)}");

        Assert.AreEqual(H.ExpectedError("413 Content Too Large", "SIZE_INVALID", "provided length did not match content length"), response);
    }

    [TestMethod]
    public async Task ServeAsync_ManifestAnnouncedPast4MiB_ClosesTheConnection()
    {
        var response = await H.AllowingUploads().SendRawAsync(
            $"PUT /v2/app/manifests/v1 HTTP/1.1\r\nHost: registry.test\r\nContent-Type: {H.ManifestMediaType}\r\nContent-Length: {OciRepository.MaxManifestBytes + 1}\r\n\r\n");

        Assert.AreEqual(H.ExpectedError("413 Content Too Large", "MANIFEST_INVALID", "manifest invalid"), response);
    }

    [TestMethod]
    public async Task ServeAsync_MountPastMaxFilesizeWithNoBody_KeepsTheConnectionOpen()
    {
        var harness = AcceptingBlobsOfAtMost40Bytes();
        harness.CreateRepository("source");
        var large = harness.WriteBlob("source", new string('x', 50));

        var response = await harness.SendRawAsync(
            $"POST /v2/target/blobs/uploads/?mount={large}&from=source HTTP/1.1\r\nHost: registry.test\r\nContent-Length: 0\r\n\r\n");

        Assert.AreEqual(KeptOpen("SIZE_INVALID", "provided length did not match content length"), response);
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedManifestPast4MiBReadWhole_KeepsTheConnectionOpen()
    {
        var size = OciRepository.MaxManifestBytes + 1;
        var body = new string(' ', (int)size);

        var response = await H.AllowingUploads().SendRawAsync(
            $"PUT /v2/app/manifests/v1 HTTP/1.1\r\nHost: registry.test\r\nContent-Type: {H.ManifestMediaType}\r\nTransfer-Encoding: chunked\r\n\r\n{size:x}\r\n{body}\r\n0\r\n\r\n");

        Assert.AreEqual(KeptOpen("MANIFEST_INVALID", "manifest invalid"), response);
    }

    [TestMethod]
    public async Task ServeAsync_MountPastMaxFilesizeWithNoBodyToAStalledClient_GivesUpAfterOneSecondWithoutAborting()
    {
        var harness = AcceptingBlobsOfAtMost40Bytes();
        harness.CreateRepository("source");
        var large = harness.WriteBlob("source", new string('x', 50));

        await AssertGivesUpAfterOneSecondAsync(
            harness,
            $"POST /v2/app/blobs/uploads/?mount={large}&from=source",
            "Content-Length: 0\r\n\r\n",
            "repository:source:pull");
    }

    [TestMethod]
    public async Task ServeAsync_ChunkedManifestPast4MiBReadWholeToAStalledClient_GivesUpAfterOneSecondWithoutAborting()
    {
        var size = OciRepository.MaxManifestBytes + 1;
        var body = new string(' ', (int)size);

        await AssertGivesUpAfterOneSecondAsync(
            H.AllowingUploads(),
            "PUT /v2/app/manifests/v1",
            $"Content-Type: {H.ManifestMediaType}\r\nTransfer-Encoding: chunked\r\n\r\n{size:x}\r\n{body}\r\n0\r\n\r\n");
    }

    private static H AcceptingBlobsOfAtMost40Bytes() => new(new ContentExposureOptions { AllowUploads = true, MaxUploadBytes = 40 });

    private static string KeptOpen(string code, string message) =>
        H.ExpectedError("413 Content Too Large", code, message).Replace("Connection: close\r\n", string.Empty, StringComparison.Ordinal);

    private static async Task AssertGivesUpAfterOneSecondAsync(H harness, string requestLine, string fieldsAndBody, params string[] moreScopes)
    {
        var token = await harness.FetchTokenAsync(["repository:app:*", .. moreScopes]);
        var connection = new UnitTestStalledWriteConnection(Encoding.Latin1.GetBytes(
            $"{requestLine} HTTP/1.1\r\nHost: registry.test\r\nAuthorization: Bearer {token}\r\n{fieldsAndBody}"));

        var serving = harness.Server.ServeAsync(connection, harness.Context());
        await connection.WriteStarted.WaitAsync(RealTimeGuard);
        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(999));

        Assert.IsFalse(serving.IsCompleted, "The exchange ended before the deadline.");

        harness.TimeProvider.Advance(TimeSpan.FromMilliseconds(1));
        await serving.WaitAsync(RealTimeGuard);

        Assert.IsFalse(connection.Aborted);
        CollectionAssert.Contains(
            harness.Log.Notes.ToList(),
            "The 413 was not written within its 1-second write deadline; the connection is closed without it.");
    }
}
