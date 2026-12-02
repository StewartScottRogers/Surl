using System.Text;
using Surl.Content;
using H = Surl.Extended.Protocol.OciRegistry.OciRegistryServerHarness;

namespace Surl.Extended.Protocol.OciRegistry;

/// <summary>
/// Creating a repository on its first push, and the names and shares that refuse one
/// (ADR-0115, decisions 2.2 and 2.3); under the name of a share the caller may not read, a push
/// is answered as under a name that is not there and kept apart from the share (ADR-0194).
/// </summary>
[TestClass]
public sealed class OciRepositoryCreationTests
{
    private const string Denied = "requested access to the resource is denied";

    private const string Blob = "hello world";

    [TestMethod]
    public async Task OpenOrCreateAsync_PushToAReadOnlyShare_Returns403Denied()
    {
        var harness = new H(new ContentExposureOptions { AllowUploads = true }, H.Share("ro", share => new ContentShare(share.Name, share.Path, share.FileSystem) { IsReadOnly = true }));

        var response = await harness.SendAsync("POST", "/v2/ro/app/blobs/uploads/", "Content-Length: 0");

        Assert.AreEqual(H.ExpectedError("403 Forbidden", "DENIED", Denied), response);
    }

    [TestMethod]
    public async Task OpenOrCreateAsync_PushToAShareTheCallerMayOnlyRead_Returns403Denied()
    {
        var harness = new H(
            new ContentExposureOptions { AllowUploads = true },
            H.Share("team", share => new ContentShare(share.Name, share.Path, share.FileSystem) { Grants = new Dictionary<string, ContentShareAccess> { [ContentShare.EveryoneMember] = ContentShareAccess.Read } }));

        var response = await harness.SendAsync("POST", "/v2/team/app/blobs/uploads/", "Content-Length: 0");

        Assert.AreEqual(H.ExpectedError("403 Forbidden", "DENIED", Denied), response);
    }

    [TestMethod]
    [DataRow(false, "/app")]
    [DataRow(true, "/app")]
    [DataRow(false, "")]
    public async Task OpenOrCreateAsync_PushUnderAHiddenSharesName_AnswersAsUnderAMissingName(bool hiddenByScheme, string suffix)
    {
        // Each push has its own registry, so both open upload session number 1.
        var underMissingName = WithHiddenShare(hiddenByScheme);
        var underShareName = WithHiddenShare(hiddenByScheme);

        var missing = await underMissingName.SendAsync("POST", $"/v2/nothing{suffix}/blobs/uploads/", "Content-Length: 0");
        var hidden = await underShareName.SendAsync("POST", $"/v2/private{suffix}/blobs/uploads/", "Content-Length: 0");

        StringAssert.StartsWith(missing, "HTTP/1.1 202 Accepted\r\n");
        Assert.AreEqual(missing.Replace("nothing", "private", StringComparison.Ordinal), hidden);
    }

    [TestMethod]
    [DataRow(false, "/app")]
    [DataRow(true, "/app")]
    [DataRow(false, "")]
    public async Task OpenOrCreateAsync_BlobUploadedUnderAHiddenSharesName_IsStoredAndPulledAsUnderAMissingName(bool hiddenByScheme, string suffix)
    {
        var underMissingName = WithHiddenShare(hiddenByScheme);
        var underShareName = WithHiddenShare(hiddenByScheme);
        var digest = H.Sha256Of(Blob);

        var missingPush = await underMissingName.SendWithBodyAsync("POST", $"/v2/nothing{suffix}/blobs/uploads/?digest={digest}", Blob);
        var hiddenPush = await underShareName.SendWithBodyAsync("POST", $"/v2/private{suffix}/blobs/uploads/?digest={digest}", Blob);
        var missingPull = await underMissingName.SendAsync("GET", $"/v2/nothing{suffix}/blobs/{digest}");
        var hiddenPull = await underShareName.SendAsync("GET", $"/v2/private{suffix}/blobs/{digest}");

        StringAssert.StartsWith(missingPush, "HTTP/1.1 201 Created\r\n");
        Assert.AreEqual(missingPush.Replace("nothing", "private", StringComparison.Ordinal), hiddenPush);
        StringAssert.EndsWith(missingPull, $"\r\n\r\n{Blob}");
        Assert.AreEqual(missingPull, hiddenPull);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OpenOrCreateAsync_PushUnderAHiddenSharesName_LeavesTheSharesContentUnchanged(bool hiddenByScheme)
    {
        const string SharesOwnLayout = "the share's own layout";
        var harness = WithHiddenShare(hiddenByScheme);
        harness.WriteFile("shares/private/app/oci-layout", SharesOwnLayout);
        var digest = H.Sha256Of(Blob);

        var response = await harness.SendWithBodyAsync("POST", $"/v2/private/app/blobs/uploads/?digest={digest}", Blob);

        StringAssert.StartsWith(response, "HTTP/1.1 201 Created\r\n");
        var shareFolder = Path.Join(InMemoryContentFileSystem.RootPath, "shares", "private");
        Assert.AreEqual("app", harness.FileSystem.EnumerateDirectoryEntryNames(shareFolder).Single());
        Assert.AreEqual("oci-layout", harness.FileSystem.EnumerateDirectoryEntryNames(Path.Join(shareFolder, "app")).Single());
        Assert.AreEqual(SharesOwnLayout, Encoding.UTF8.GetString(harness.ReadFile("shares/private/app/oci-layout")!));
        var keptApart = harness.ReadFile($".surl/hidden-share-names/private/app/blobs/sha256/{digest["sha256:".Length..]}");
        Assert.IsNotNull(keptApart);
        Assert.AreEqual(Blob, Encoding.UTF8.GetString(keptApart));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ServeAsync_BlobReplacedKeepingLengthAndLastWriteTimeUnderAHiddenSharesName_IsAnsweredAsUnderAMissingName(bool hiddenByScheme)
    {
        const string SameLength = "HELLO WORLD";
        var underMissingName = WithHiddenShare(hiddenByScheme);
        var underShareName = WithHiddenShare(hiddenByScheme);
        var digest = H.Sha256Of(Blob);
        var hex = digest["sha256:".Length..];
        await underMissingName.SendWithBodyAsync("POST", $"/v2/nothing/app/blobs/uploads/?digest={digest}", Blob);
        await underShareName.SendWithBodyAsync("POST", $"/v2/private/app/blobs/uploads/?digest={digest}", Blob);
        await underMissingName.SendAsync("GET", $"/v2/nothing/app/blobs/{digest}");
        await underShareName.SendAsync("GET", $"/v2/private/app/blobs/{digest}");

        underMissingName.WriteFile($"nothing/app/blobs/sha256/{hex}", SameLength);
        underShareName.WriteFile($".surl/hidden-share-names/private/app/blobs/sha256/{hex}", SameLength);
        var missing = await underMissingName.SendAsync("GET", $"/v2/nothing/app/blobs/{digest}");
        var hidden = await underShareName.SendAsync("GET", $"/v2/private/app/blobs/{digest}");

        Assert.AreEqual(missing.Replace("nothing", "private", StringComparison.Ordinal), hidden);
        Assert.AreEqual(
            underMissingName.ReadsOf($"nothing/app/blobs/sha256/{hex}"),
            underShareName.ReadsOf($".surl/hidden-share-names/private/app/blobs/sha256/{hex}"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ServeAsync_CheckCachedUnderAHiddenSharesName_NeverVouchesForTheSharesFileOrTheShadowedRootEntry(bool hiddenByScheme)
    {
        var harness = WithHiddenShare(hiddenByScheme);
        var digest = H.Sha256Of(Blob);
        var hex = digest["sha256:".Length..];
        await harness.SendWithBodyAsync("POST", $"/v2/private/app/blobs/uploads/?digest={digest}", Blob);
        await harness.SendAsync("GET", $"/v2/private/app/blobs/{digest}");

        Assert.IsTrue(await harness.MetadataIndex!.IsDigestVerifiedAsync($".surl/hidden-share-names/private/app/blobs/sha256/{hex}", digest, CancellationToken.None));
        Assert.IsFalse(await harness.MetadataIndex.IsDigestVerifiedAsync($"private/app/blobs/sha256/{hex}", digest, CancellationToken.None));
    }

    [TestMethod]
    [DataRow("team")]
    [DataRow("team/app")]
    public async Task OpenOrCreateAsync_PushToAWritableShareWhoseDirectoryIsMissing_Returns404AndCreatesNothing(string name)
    {
        var harness = new H(
            new ContentExposureOptions { AllowUploads = true },
            H.Share("team", share => new ContentShare(share.Name, share.Path, share.FileSystem) { Grants = new Dictionary<string, ContentShareAccess> { [UnitTestAuthenticationPolicy.UserName] = ContentShareAccess.ReadWrite } }));
        var shareFolder = Path.Join(InMemoryContentFileSystem.RootPath, "shares", "team");
        harness.FileSystem.RemoveEmptyDirectory(shareFolder);

        var response = await harness.SendAsync("POST", $"/v2/{name}/blobs/uploads/", "Content-Length: 0");

        Assert.AreEqual(H.ExpectedError("404 Not Found", "NAME_UNKNOWN", "repository name not known to registry"), response);
        Assert.AreEqual(ContentEntryKind.None, harness.FileSystem.GetEntryKind(shareFolder));
        Assert.AreEqual(ContentEntryKind.None, harness.FileSystem.GetEntryKind(Path.Join(InMemoryContentFileSystem.RootPath, ".surl")));
    }

    [TestMethod]
    public async Task OpenOrCreateAsync_PushToAWritableShare_CreatesTheRepositoryInIt()
    {
        var harness = new H(new ContentExposureOptions { AllowUploads = true }, H.Share("team", share => share));

        var response = await harness.SendAsync("POST", "/v2/team/app/blobs/uploads/", "Content-Length: 0");

        StringAssert.StartsWith(response, "HTTP/1.1 202 Accepted\r\n");
        Assert.IsNotNull(harness.ReadFile("shares/team/app/oci-layout"));
    }

    [TestMethod]
    [DataRow("file/app", "file")]
    [DataRow("lib/blobs/app", "lib/oci-layout")]
    [DataRow("busy", "busy/notes.txt")]
    [DataRow("con/app", null)]
    public async Task OpenOrCreateAsync_NameInTheWay_Returns400NameInvalid(string name, string? existingFile)
    {
        var harness = H.AllowingUploads();
        if (existingFile is not null)
        {
            harness.WriteFile(existingFile, "x");
        }

        var response = await harness.SendAsync("POST", $"/v2/{name}/blobs/uploads/", "Content-Length: 0");

        Assert.AreEqual(H.ExpectedError("400 Bad Request", "NAME_INVALID", "invalid repository name"), response);
    }

    [TestMethod]
    public async Task OpenOrCreateAsync_EmptyFolderInAReadOnlyShare_Returns403Denied()
    {
        var harness = new H(new ContentExposureOptions { AllowUploads = true }, H.Share("ro", share => new ContentShare(share.Name, share.Path, share.FileSystem) { IsReadOnly = true }));
        harness.FileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "shares", "ro", "app"));

        var response = await harness.SendAsync("POST", "/v2/ro/app/blobs/uploads/", "Content-Length: 0");

        Assert.AreEqual(H.ExpectedError("403 Forbidden", "DENIED", Denied), response);
    }

    [TestMethod]
    public async Task OpenOrCreateAsync_EmptyFolderAndARepositoryBeside_AreUsed()
    {
        var harness = H.AllowingUploads();
        harness.CreateRepository("library");
        harness.FileSystem.CreateDirectory(Path.Join(InMemoryContentFileSystem.RootPath, "library", "alpine"));

        var response = await harness.SendAsync("POST", "/v2/library/alpine/blobs/uploads/", "Content-Length: 0");

        StringAssert.StartsWith(response, "HTTP/1.1 202 Accepted\r\n");
        Assert.IsNotNull(harness.ReadFile("library/alpine/oci-layout"));
    }

    // A registry that accepts uploads, with a share "private" the harness's caller may not read:
    // hidden from the oci scheme, or granted to another account only.
    private static H WithHiddenShare(bool hiddenByScheme) => new(
        new ContentExposureOptions { AllowUploads = true },
        H.Share("private", share => new ContentShare(share.Name, share.Path, share.FileSystem)
        {
            Schemes = hiddenByScheme ? new HashSet<string> { "ftp" } : null,
            Grants = hiddenByScheme ? null : new Dictionary<string, ContentShareAccess> { ["alice"] = ContentShareAccess.ReadWrite },
        }));
}
