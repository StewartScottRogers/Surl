using System.Text;
using Surl.Content;
using H = Surl.Extended.Protocol.OciRegistry.OciRegistryServerHarness;

namespace Surl.Extended.Protocol.OciRegistry;

/// <summary>
/// How the registry keeps its repositories in the content store: <c>index.json</c> rewritten
/// whole, content surviving a restart, upload staging (ADR-0115, decision 2.1; ADR-0130, decisions
/// 1, 3 and 6), and <c>Accept</c> never changing what a manifest pull serves.
/// </summary>
[TestClass]
public sealed class OciStoreRowsTests
{
    private const string Blob = "hello world";

    private static readonly string BlobDigest = H.Sha256Of(Blob);

    private static readonly string Session1 = H.SessionId(1);

    [TestMethod]
    public async Task AnswerAsync_ManifestPush_RewritesIndexJsonByRenamingAHiddenTemporaryFileOverIt()
    {
        var harness = RepositoryWithConfig();

        await PushAsync(harness, "v1", ManifestOf("one"));

        var move = harness.CountingFileSystem.ReplacingMoves.Single(candidate => Path.GetFileName(candidate.Destination) == "index.json");
        StringAssert.StartsWith(Path.GetFileName(move.Source), ".surl-upload-");
        Assert.AreEqual(Path.GetDirectoryName(move.Destination), Path.GetDirectoryName(move.Source));
        Assert.IsFalse(NamesIn(harness, "app").Any(name => name.StartsWith(".surl-upload-", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AnswerAsync_TwoPushesToOneRepositoryAtOnce_BothTagsEndUpInIndexJson()
    {
        var harness = RepositoryWithConfig();

        var answers = await Task.WhenAll(PushAsync(harness, "a", ManifestOf("a")), PushAsync(harness, "b", ManifestOf("b")));

        Assert.IsTrue(answers.All(answer => answer.StartsWith("HTTP/1.1 201 Created\r\n", StringComparison.Ordinal)));
        var index = Encoding.UTF8.GetString(harness.ReadFile("app/index.json")!);
        StringAssert.Contains(index, "\"org.opencontainers.image.ref.name\":\"a\"");
        StringAssert.Contains(index, "\"org.opencontainers.image.ref.name\":\"b\"");
    }

    [TestMethod]
    public async Task ServeAsync_AfterARestartOverTheSameStore_PullsWhatWasPushed()
    {
        var harness = RepositoryWithConfig();
        var manifest = ManifestOf("kept");
        await harness.SendWithBodyAsync("POST", $"/v2/app/blobs/uploads/?digest={BlobDigest}", Blob);
        await PushAsync(harness, "v1", manifest);

        harness.RestartServer();
        var blob = await harness.SendAsync("GET", $"/v2/app/blobs/{BlobDigest}");
        var byTag = await harness.SendAsync("GET", "/v2/app/manifests/v1");
        var tags = await harness.SendAsync("GET", "/v2/app/tags/list");

        StringAssert.EndsWith(blob, $"\r\n\r\n{Blob}");
        StringAssert.EndsWith(byTag, $"\r\n\r\n{manifest}");
        StringAssert.Contains(tags, "\"tags\":[\"v1\"]");
    }

    [TestMethod]
    public async Task AnswerSessionAsync_ChunkSentButNotCompleted_LeavesNoBlobAndNoFileAtTheStagingName()
    {
        var harness = H.AllowingUploads();
        await harness.SendAsync("POST", "/v2/app/blobs/uploads/", "Content-Length: 0");

        await harness.SendWithBodyAsync("PATCH", $"/v2/app/blobs/uploads/{Session1}", Blob, "Content-Type: application/octet-stream");
        var pulled = await harness.SendAsync("GET", $"/v2/app/blobs/{BlobDigest}");

        StringAssert.StartsWith(pulled, "HTTP/1.1 404 Not Found\r\n");
        Assert.IsNull(harness.ReadFile($"app/blobs/oci-upload-{Session1}"));
        Assert.IsTrue(NamesIn(harness, "app/blobs").Any(name => name.StartsWith(".surl-upload-", StringComparison.Ordinal)), "The bytes wait in the store's hidden temporary file.");
    }

    [TestMethod]
    public async Task ServeAsync_StagingFileLeftByAKilledProcess_SurvivesARestartAndIsNeverServedAsABlob()
    {
        var harness = H.AllowingUploads();
        harness.CreateRepository("app");
        harness.WriteFile($"app/blobs/oci-upload-{Session1}", Blob);

        harness.RestartServer();
        var pulled = await harness.SendAsync("GET", $"/v2/app/blobs/{BlobDigest}");

        StringAssert.StartsWith(pulled, "HTTP/1.1 404 Not Found\r\n");
        Assert.AreEqual(Blob, Encoding.UTF8.GetString(harness.ReadFile($"app/blobs/oci-upload-{Session1}")!));
    }

    [TestMethod]
    [DataRow("application/vnd.docker.distribution.manifest.v2+json")]
    [DataRow("text/plain")]
    [DataRow("application/vnd.oci.image.index.v1+json, application/json;q=0.1")]
    public async Task ServeAsync_ManifestPulledWithAnAcceptItIsNot_IsServedUnchanged(string accept)
    {
        var harness = new H();
        harness.CreateRepository("app");
        var manifest = ManifestOf("stored");
        harness.WriteBlob("app", manifest);
        harness.WriteIndex("app", H.Descriptor(H.ManifestMediaType, manifest, "latest"));

        var response = await harness.SendAsync("GET", "/v2/app/manifests/latest", $"Accept: {accept}");

        Assert.AreEqual(
            $"HTTP/1.1 200 OK\r\n{H.CommonFields}Content-Type: {H.ManifestMediaType}\r\nDocker-Content-Digest: {H.Sha256Of(manifest)}\r\n"
                + $"Content-Length: {manifest.Length}\r\nConnection: close\r\n\r\n{manifest}",
            response);
    }

    private static IEnumerable<string> NamesIn(H harness, string relativeFolder) =>
        harness.FileSystem.EnumerateDirectoryEntryNames(Path.Join([InMemoryContentFileSystem.RootPath, .. relativeFolder.Split('/')])).Select(Path.GetFileName)!;

    private static Task<string> PushAsync(H harness, string reference, string manifest) =>
        harness.SendWithBodyAsync("PUT", $"/v2/app/manifests/{reference}", manifest, $"Content-Type: {H.ManifestMediaType}");

    private static string ManifestOf(string annotation) =>
        $"{{\"schemaVersion\":2,\"mediaType\":\"{H.ManifestMediaType}\",\"config\":{H.Descriptor("application/vnd.oci.image.config.v1+json", "{}")},\"layers\":[],\"annotations\":{{\"note\":\"{annotation}\"}}}}";

    private static H RepositoryWithConfig()
    {
        var harness = H.AllowingUploads();
        harness.CreateRepository("app");
        harness.WriteBlob("app", "{}");

        return harness;
    }
}
