using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-3132: a test sets a stored entry's owner and group and reads them in a listing (ADR-0241, decision 6).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task Files_SetOwnerAsync_AFileAndAFolderListTheirOwnersAndGroups()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, token);
        await server.Files.PutAsync("/dir/a.txt", "x"u8.ToArray(), token);
        await server.Files.PutAsync("/b.txt", "y"u8.ToArray(), token);

        await server.Files.SetOwnerAsync("/b.txt", 1000, 2000);
        await server.Files.SetOwnerAsync("/dir", uint.MaxValue, 0);
        var listed = await server.Files.ListAsync("/", null, 100, token);

        var file = listed.Entries.Single(entry => entry.Name == "b.txt");
        var folder = listed.Entries.Single(entry => entry.Name == "dir");
        Assert.AreEqual(1000u, file.OwnerId);
        Assert.AreEqual(2000u, file.GroupId);
        Assert.AreEqual(uint.MaxValue, folder.OwnerId);
        Assert.AreEqual(0u, folder.GroupId);
    }

    [TestMethod]
    public async Task Files_SetOwnerAsync_AMissingPathIsAbsentAndBadArgumentsThrow()
    {
        var seams = new ApiTestSeams();
        var token = TestContext.CancellationToken;
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options(Http), seams.Host, token);

        var missing = await Assert.ThrowsExactlyAsync<SurlSeedRefusedException>(() => server.Files.SetOwnerAsync("/nope.txt", 1, 1));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.Files.SetOwnerAsync(null!, 1, 1));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => server.Files.SetOwnerAsync("relative.txt", 1, 1));

        Assert.AreEqual(StoreKind.Content, missing.Store);
        Assert.AreEqual("Absent", missing.Refusal);
    }
}
