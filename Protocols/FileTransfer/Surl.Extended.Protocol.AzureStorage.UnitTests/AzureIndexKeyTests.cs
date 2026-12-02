using Surl.Content;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// The keys the Azure Storage server keeps blob metadata under for a caller who may not read the
/// share "team": under its name the caller's blobs keep their metadata as under the root name
/// "nothing", and the share's and the root's own blobs are untouched (ADR-0194, Amendment 1).
/// </summary>
[TestClass]
public sealed class AzureIndexKeyTests
{
    private const string HiddenName = "team";

    private const string RootName = "nothing";

    private static readonly string[] PutFields = ["x-ms-blob-type: BlockBlob", "x-ms-blob-content-type: text/x-outsider", "x-ms-meta-colour: green"];

    [TestMethod]
    public async Task ServeAsync_GetBlobPropertiesOfADeniedCallersPutUnderAHiddenSharesName_EchoesItsMetadataAsUnderARootName()
    {
        var (harness, _) = HarnessHidingTeam();
        var answers = new List<string>();

        foreach (var container in new[] { HiddenName, RootName })
        {
            CreateFolderAsTheOutsider(harness, container);
            await harness.SendWithBearerAndBodyAsync("PUT", $"/{container}/doc.txt", "outsider", PutFields);
            answers.Add(WithoutRequestId(await harness.SendWithBearerAsync("HEAD", $"/{container}/doc.txt")));
        }

        StringAssert.Contains(answers[0], "\r\nContent-Type: text/x-outsider\r\n");
        StringAssert.Contains(answers[0], "\r\nx-ms-meta-colour: green\r\n");
        Assert.AreEqual(answers[1], answers[0]);
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheSharesBlobAtTheKeyUnchanged()
    {
        var (harness, shareFiles) = HarnessHidingTeam();
        AzureServerHarness.WriteFile(shareFiles, "doc.txt", "secret");
        var before = WithoutRequestId(await SendAsTheShareReaderAsync(harness, "HEAD", $"/{HiddenName}/doc.txt"));
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBearerAndBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider", PutFields);

        var after = WithoutRequestId(await SendAsTheShareReaderAsync(harness, "HEAD", $"/{HiddenName}/doc.txt"));
        StringAssert.StartsWith(before, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(before, after);
        Assert.IsFalse(after.Contains("x-ms-meta-colour", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheShadowedRootBlobsMetadata()
    {
        var (harness, _) = HarnessHidingTeam();
        harness.CreateFolder(HiddenName);
        harness.WriteFile($"{HiddenName}/doc.txt", "shadowed");
        await harness.Index.StoreAsync($"{HiddenName}/doc.txt", new ObjectMetadata { ContentType = "text/x-shadowed" }, CancellationToken.None);
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBearerAndBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider", PutFields);

        var shadowed = await harness.Index.ReadAsync($"{HiddenName}/doc.txt", CancellationToken.None);
        Assert.AreEqual("text/x-shadowed", shadowed.Properties!.ContentType);
    }

    // The share "team" grants only alice, so the anonymous account the harness's policy logs in is denied it.
    private static (AzureServerHarness Harness, InMemoryContentFileSystem ShareFiles) HarnessHidingTeam()
    {
        var shareFiles = new InMemoryContentFileSystem(new FixedTimeProvider(AzureServerHarness.Now));
        var share = new ContentShare(HiddenName, AzureServerHarness.Root, shareFiles)
        {
            Grants = new Dictionary<string, ContentShareAccess> { ["alice"] = ContentShareAccess.ReadWrite },
        };

        return (new AzureServerHarness(exposure: AzureServerHarness.Writable, shares: [share]), shareFiles);
    }

    private static void CreateFolderAsTheOutsider(AzureServerHarness harness, string name) =>
        Assert.AreEqual(
            ContentChangeResult.Done,
            harness.Store.CreateDirectory(harness.Store.MapRequestPathForCaller($"/{name}", ContentCaller.Anonymous(AzureStorageProtocolServer.BlobScheme))));

    private static async Task<string> SendAsTheShareReaderAsync(AzureServerHarness harness, string method, string target)
    {
        var reader = new AzureServerHarness(exposure: AzureServerHarness.Writable, shares: harness.Store.Shares, accountName: "alice");
        var response = await reader.SendWithBearerAsync(method, target);

        return response;
    }

    private static string WithoutRequestId(string response) =>
        response.Replace(AzureServerHarness.RequestIdOf(response), "{RequestId}", StringComparison.Ordinal);
}
