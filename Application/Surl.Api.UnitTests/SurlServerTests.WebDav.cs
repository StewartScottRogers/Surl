namespace Surl.Api;

// BL-2654: SurlServerOptions.WebDav is --webdav, so a PROPFIND of a folder is answered 207 (ADR-0213).
public sealed partial class SurlServerTests
{
    private const string PropfindDepthOne = "PROPFIND / HTTP/1.1\r\nHost: x\r\nDepth: 1\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task StartAsync_WebDav_AnswersPropfindOfDepthOneWithAMultiStatusListingTwoFilesAndAFolder()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        options.WebDav = true;
        options.Files["a.txt"] = "a"u8.ToArray();
        options.Files["b.txt"] = "b"u8.ToArray();
        options.Files["docs/c.txt"] = "c"u8.ToArray();
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", PropfindDepthOne);

        StringAssert.StartsWith(reply, "HTTP/1.1 207 ");
        StringAssert.Contains(reply, "a.txt");
        StringAssert.Contains(reply, "b.txt");
        StringAssert.Contains(reply, "docs");
    }

    [TestMethod]
    public async Task StartAsync_WithoutWebDav_AnswersPropfindNotImplemented()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options(Http);
        options.AllowAnonymous = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var reply = await ServeAsync(seams, "http", PropfindDepthOne);

        StringAssert.StartsWith(reply, "HTTP/1.1 501 ");
    }
}
