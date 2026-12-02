using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// The keys the Cloud Storage server keeps object metadata under for a caller who may not read the
/// share "team": under its name the caller's objects keep their metadata as under the root name
/// "nothing", and the share's and the root's own objects are untouched (ADR-0194, Amendment 1).
/// </summary>
[TestClass]
public sealed class GcsIndexKeyHiddenShareNameTests
{
    private const string HiddenName = "team";

    private const string RootName = "nothing";

    private const string Patch = "{\"contentType\":\"text/x-patched\",\"metadata\":{\"shape\":\"round\"}}";

    // The policy logs the Bearer token in as the empty name, which stands for no named account.
    private static readonly ContentCaller Outsider = ContentCaller.Anonymous(GoogleCloudStorageProtocolServer.Scheme);

    [TestMethod]
    [DataRow("PATCH")]
    [DataRow("PUT")]
    public async Task ServeAsync_ADeniedCallersMetadataChangeUnderAHiddenSharesName_AnswersAsUnderARootName(string method)
    {
        var (harness, _) = HarnessHidingTeam();
        var answers = new List<string>();

        foreach (var bucket in new[] { HiddenName, RootName })
        {
            CreateFolderAsTheOutsider(harness, bucket);
            await harness.SendWithBearerAndBodyAsync("PUT", $"/{bucket}/doc.txt", "outsider", "x-goog-meta-colour: green");
            answers.Add(await harness.SendWithBearerAndBodyAsync(method, $"/storage/v1/b/{bucket}/o/doc.txt", Patch));
        }

        StringAssert.StartsWith(answers[1], "HTTP/1.1 200 OK\r\n");
        StringAssert.StartsWith(answers[0], "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(answers[0], "\"contentType\":\"text/x-patched\"");
        StringAssert.Contains(answers[0], "\"metageneration\":\"2\"");
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutAndMetadataChangeUnderAHiddenSharesName_LeaveTheSharesObjectAtTheKeyUnchanged()
    {
        var (harness, shareFiles) = HarnessHidingTeam();
        GcsServerHarness.WriteFile(shareFiles, "doc.txt", "secret");
        var before = await SendAsTheShareReaderAsync(harness, $"/storage/v1/b/{HiddenName}/o/doc.txt");
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBearerAndBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider", "x-goog-meta-colour: green");
        await harness.SendWithBearerAndBodyAsync("PATCH", $"/storage/v1/b/{HiddenName}/o/doc.txt", Patch);

        var after = await SendAsTheShareReaderAsync(harness, $"/storage/v1/b/{HiddenName}/o/doc.txt");
        StringAssert.StartsWith(before, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(before, after);
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutAndMetadataChangeUnderAHiddenSharesName_LeaveTheShadowedRootObjectsMetadata()
    {
        var (harness, _) = HarnessHidingTeam();
        harness.CreateFolder(HiddenName);
        harness.WriteFile($"{HiddenName}/doc.txt", "shadowed");
        await harness.Index.StoreAsync($"{HiddenName}/doc.txt", new ObjectMetadata { ContentType = "text/x-shadowed" }, CancellationToken.None);
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBearerAndBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider");
        await harness.SendWithBearerAndBodyAsync("PATCH", $"/storage/v1/b/{HiddenName}/o/doc.txt", Patch);

        var shadowed = await harness.Index.ReadAsync($"{HiddenName}/doc.txt", CancellationToken.None);
        Assert.AreEqual("text/x-shadowed", shadowed.Properties!.ContentType);
    }

    [TestMethod]
    public async Task ServeAsync_HeadAndListOfADeniedCallersObjectsUnderAHiddenSharesName_AnswerAsUnderARootName()
    {
        var (harness, _) = HarnessHidingTeam();
        var heads = new List<string>();
        var listings = new List<string>();
        var jsonListings = new List<string>();

        foreach (var bucket in new[] { HiddenName, RootName })
        {
            CreateFolderAsTheOutsider(harness, bucket);
            await harness.SendWithBearerAndBodyAsync("PUT", $"/{bucket}/folder/", string.Empty);
            await harness.SendWithBearerAndBodyAsync("PUT", $"/{bucket}/folder/doc.txt", "outsider", "Content-Type: text/x-outsider", "x-goog-meta-colour: green");
            heads.Add(await harness.SendWithBearerAsync("HEAD", $"/{bucket}/folder/doc.txt"));
            listings.Add(BodyOf(await harness.SendWithBearerAsync("GET", $"/{bucket}")).Replace($"<Name>{bucket}</Name>", "<Name/>", StringComparison.Ordinal));
            jsonListings.Add(BodyOf(await harness.SendWithBearerAsync("GET", $"/storage/v1/b/{bucket}/o")).Replace(bucket, "{bucket}", StringComparison.Ordinal));
        }

        StringAssert.Contains(heads[0], "\r\nContent-Type: text/x-outsider\r\n");
        StringAssert.Contains(heads[0], "\r\nx-goog-meta-colour: green\r\n");
        Assert.AreEqual(heads[1], heads[0]);
        StringAssert.Contains(listings[0], "<Key>folder/</Key>");
        Assert.AreEqual(listings[1], listings[0]);
        StringAssert.Contains(jsonListings[0], "text/x-outsider");
        Assert.AreEqual(jsonListings[1], jsonListings[0]);
    }

    // The share "team" grants only alice, so the outsider the policy logs in is denied it.
    private static (GcsServerHarness Harness, InMemoryContentFileSystem ShareFiles) HarnessHidingTeam()
    {
        var shareFiles = new InMemoryContentFileSystem(new FixedTimeProvider(GcsServerHarness.Now));
        var share = new ContentShare(HiddenName, GcsServerHarness.Root, shareFiles)
        {
            Grants = new Dictionary<string, ContentShareAccess> { ["alice"] = ContentShareAccess.ReadWrite },
        };

        return (new GcsServerHarness(exposure: GcsServerHarness.Writable, shares: [share]), shareFiles);
    }

    private static void CreateFolderAsTheOutsider(GcsServerHarness harness, string name) =>
        Assert.AreEqual(ContentChangeResult.Done, harness.Store.CreateDirectory(harness.Store.MapRequestPathForCaller($"/{name}", Outsider)));

    private static async Task<string> SendAsTheShareReaderAsync(GcsServerHarness harness, string target)
    {
        var server = new GoogleCloudStorageProtocolServer(harness.Store, harness.Index, new UnitTestGcsAuthenticationPolicy(allowsAnonymous: false) { AccountName = "alice" }, harness.TimeProvider);
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes($"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:4443\r\n{GcsServerHarness.BearerField}\r\nConnection: close\r\n\r\n")]);
        await server.ServeAsync(connection, harness.Context());

        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    private static string BodyOf(string response) => response[(response.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
}
