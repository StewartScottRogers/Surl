using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2333: a test marks a stored file read-only and writable again (ADR-0198, decision 6), proved over HTTP.
public sealed partial class SurlServerTests
{
    private static string HttpPut(string path, string body) =>
        $"PUT {path} HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";

    private static SurlServerOptions UploadOptions()
    {
        var options = ApiTestSeams.Options(Http);
        options.AdditionalArguments.Add("--allow-uploads");
        options.AdditionalArguments.Add("--allow-anonymous");
        return options;
    }

    [TestMethod]
    public async Task Files_SetReadOnlyAsync_AReadOnlyFileRefusesAPutOverHttpKeepsItsBytesAndAcceptsOneOnceWritable()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(UploadOptions(), seams.Host, token);
        await server.Files.PutAsync("/a.txt", "old bytes"u8.ToArray(), token);

        await server.Files.SetReadOnlyAsync("/a.txt", true);
        var refused = await ServeAsync(seams, "http", HttpPut("/a.txt", "new bytes"));
        var got = await ServeAsync(seams, "http", HttpGet("/a.txt", null));
        var read = await server.Files.ReadAsync("/a.txt", token);
        var listed = await server.Files.ListAsync("/", null, 100, token);

        StringAssert.StartsWith(refused, "HTTP/1.1 403 ");
        StringAssert.StartsWith(got, "HTTP/1.1 200 OK\r\n");
        StringAssert.EndsWith(got, "old bytes");
        CollectionAssert.AreEqual("old bytes"u8.ToArray(), read.Bytes.ToArray());
        Assert.IsTrue(listed.Entries.Single().IsReadOnly);

        await server.Files.SetReadOnlyAsync("/a.txt", false);
        var accepted = await ServeAsync(seams, "http", HttpPut("/a.txt", "new bytes"));
        var relisted = await server.Files.ListAsync("/", null, 100, token);

        StringAssert.StartsWith(accepted, "HTTP/1.1 204 ");
        Assert.IsFalse(relisted.Entries.Single().IsReadOnly);
    }

    [TestMethod]
    public async Task Files_SetReadOnlyAsync_AMissingPathAndAFolderAreAbsentAndBadArgumentsThrow()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, token);
        await server.Files.PutAsync("/dir/a.txt", "x"u8.ToArray(), token);

        var missing = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(() => server.Files.SetReadOnlyAsync("/nope.txt", true));
        var folder = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(() => server.Files.SetReadOnlyAsync("/dir", true));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.Files.SetReadOnlyAsync(null!, true));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.Files.SetReadOnlyAsync("relative.txt", true));

        Assert.AreEqual(StoreKind.Content, missing.Store);
        Assert.AreEqual("Absent", missing.Refusal);
        Assert.AreEqual("Absent", folder.Refusal);
    }
}
