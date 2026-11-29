using System.Text.RegularExpressions;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.S3;

/// <summary>
/// The keys the S3 server keeps object metadata under for a caller who may not read the share
/// "team": under its name the caller's objects keep their metadata as under the root name
/// "nothing", and the share's and the root's own objects are untouched (ADR-0194, Amendment 1).
/// </summary>
[TestClass]
public sealed partial class S3IndexKeyTests
{
    private const string HiddenName = "team";

    private const string RootName = "nothing";

    // The harness's default policy logs every unsigned request in as this account.
    private static readonly ContentCaller Outsider = ContentCaller.ForAccount(UnitTestS3AuthenticationPolicy.ExampleAccessKeyId, S3ProtocolServer.Scheme);

    [TestMethod]
    public async Task ServeAsync_HeadObjectOfADeniedCallersPutUnderAHiddenSharesName_EchoesItsMetadataAsUnderARootName()
    {
        var (harness, _) = HarnessHidingTeam();
        var answers = new List<string>();

        foreach (var bucket in new[] { HiddenName, RootName })
        {
            CreateFolderAsTheOutsider(harness, bucket);
            await harness.SendWithBodyAsync("PUT", $"/{bucket}/doc.txt", "outsider", "Content-Type: text/x-outsider", "x-amz-meta-colour: green");
            answers.Add(WithoutRequestId(await harness.SendAsync("HEAD", $"/{bucket}/doc.txt")));
        }

        StringAssert.Contains(answers[0], "\r\nContent-Type: text/x-outsider\r\n");
        StringAssert.Contains(answers[0], "\r\nx-amz-meta-colour: green\r\n");
        Assert.AreEqual(answers[1], answers[0]);
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheSharesObjectAtTheKeyUnchanged()
    {
        var (harness, shareFiles) = HarnessHidingTeam();
        S3ServerHarness.WriteFile(shareFiles, "doc.txt", "secret");
        var before = WithoutRequestId(await SendAsTheShareReaderAsync(harness, $"HEAD /{HiddenName}/doc.txt"));
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider", "Content-Type: text/x-outsider", "x-amz-meta-colour: green");

        var after = WithoutRequestId(await SendAsTheShareReaderAsync(harness, $"HEAD /{HiddenName}/doc.txt"));
        StringAssert.StartsWith(before, "HTTP/1.1 200 OK\r\n");
        Assert.AreEqual(before, after);
        Assert.IsFalse(after.Contains("x-amz-meta-colour", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheShadowedRootObjectsMetadata()
    {
        var (harness, _) = HarnessHidingTeam();
        harness.CreateFolder(HiddenName);
        harness.WriteFile($"{HiddenName}/doc.txt", "shadowed");
        await harness.Index.StoreAsync($"{HiddenName}/doc.txt", new ObjectMetadata { ContentType = "text/x-shadowed" }, CancellationToken.None);
        CreateFolderAsTheOutsider(harness, HiddenName);

        await harness.SendWithBodyAsync("PUT", $"/{HiddenName}/doc.txt", "outsider", "Content-Type: text/x-outsider");

        var shadowed = await harness.Index.ReadAsync($"{HiddenName}/doc.txt", CancellationToken.None);
        Assert.AreEqual("text/x-shadowed", shadowed.Properties!.ContentType);
    }

    [TestMethod]
    public async Task ServeAsync_ListAndDeleteOfADeniedCallersFolderObjectUnderAHiddenSharesName_AnswerAsUnderARootName()
    {
        var (harness, _) = HarnessHidingTeam();
        var listings = new List<string>();
        var listingsAfterDelete = new List<string>();

        foreach (var bucket in new[] { HiddenName, RootName })
        {
            CreateFolderAsTheOutsider(harness, bucket);
            await harness.SendAsync("PUT", $"/{bucket}/folder/", "Content-Length: 0");
            await harness.SendWithBodyAsync("PUT", $"/{bucket}/folder/doc.txt", "outsider");
            listings.Add(KeysOf(await harness.SendAsync("GET", $"/{bucket}?list-type=2")));
            await harness.SendAsync("DELETE", $"/{bucket}/folder/");
            listingsAfterDelete.Add(KeysOf(await harness.SendAsync("GET", $"/{bucket}?list-type=2")));
        }

        Assert.AreEqual("folder/,folder/doc.txt", listings[0]);
        Assert.AreEqual(listings[1], listings[0]);
        Assert.AreEqual("folder/doc.txt", listingsAfterDelete[0]);
        Assert.AreEqual(listingsAfterDelete[1], listingsAfterDelete[0]);
    }

    [TestMethod]
    public async Task ServeAsync_ADeniedCallersMultipartUploadUnderAHiddenSharesName_KeepsItsMetadata()
    {
        var (harness, _) = HarnessHidingTeam();
        CreateFolderAsTheOutsider(harness, HiddenName);

        await UploadInOnePartAsync(harness, $"/{HiddenName}/big.bin", "x-amz-meta-colour: green");

        StringAssert.Contains(await harness.SendAsync("HEAD", $"/{HiddenName}/big.bin"), "\r\nx-amz-meta-colour: green\r\n");
    }

    // --bucket writes a content path percent-encoded, as ContentShareComposition does.
    [TestMethod]
    [DataRow("/team/my%20photos")]
    [DataRow("/nothing/my%20photos")]
    public async Task ServeAsync_ABucketWhoseContentPathIsPercentEncoded_KeepsItsObjectsMetadata(string contentPath)
    {
        var (harness, _) = HarnessHidingTeam(new ContentBucket("box", contentPath));
        var top = contentPath.Split('/')[1];
        CreateFolderAsTheOutsider(harness, top);
        CreateFolderAsTheOutsider(harness, $"{top}/my%20photos");

        await harness.SendWithBodyAsync("PUT", "/box/doc.txt", "outsider", "x-amz-meta-colour: green");

        var head = await harness.SendAsync("HEAD", "/box/doc.txt");
        StringAssert.StartsWith(head, "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(head, "\r\nx-amz-meta-colour: green\r\n");
    }

    // The share "team" grants only alice, so the outsider the policy logs in is denied it.
    private static (S3ServerHarness Harness, InMemoryContentFileSystem ShareFiles) HarnessHidingTeam(params ContentBucket[] buckets)
    {
        var shareFiles = new InMemoryContentFileSystem(new FixedTimeProvider(S3ServerHarness.Now));
        var share = new ContentShare(HiddenName, S3ServerHarness.Root, shareFiles)
        {
            Grants = new Dictionary<string, ContentShareAccess> { ["alice"] = ContentShareAccess.ReadWrite },
        };

        return (new S3ServerHarness(exposure: S3ServerHarness.Writable, shares: [share], buckets: buckets), shareFiles);
    }

    private static void CreateFolderAsTheOutsider(S3ServerHarness harness, string name) =>
        Assert.AreEqual(ContentChangeResult.Done, harness.Store.CreateDirectory(harness.Store.MapRequestPathForCaller($"/{name}", Outsider)));

    private static async Task<string> SendAsTheShareReaderAsync(S3ServerHarness harness, string methodAndTarget)
    {
        var server = new S3ProtocolServer(harness.Store, harness.Index, new UnitTestS3AuthenticationPolicy { AccountName = "alice" }, harness.TimeProvider);
        var connection = new InMemoryConnection([System.Text.Encoding.Latin1.GetBytes($"{methodAndTarget} HTTP/1.1\r\nHost: s3.test\r\nConnection: close\r\n\r\n")]);
        await server.ServeAsync(connection, harness.Context());

        return System.Text.Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    private static async Task UploadInOnePartAsync(S3ServerHarness harness, string target, string metadataField)
    {
        var created = await harness.SendAsync("POST", $"{target}?uploads", metadataField);
        var uploadId = UploadIdElement().Match(created).Groups[1].Value;
        var part = await harness.SendWithBodyAsync("PUT", $"{target}?partNumber=1&uploadId={uploadId}", "outsider");
        var eTag = ETagField().Match(part).Groups[1].Value;
        var completed = await harness.SendWithBodyAsync(
            "POST",
            $"{target}?uploadId={uploadId}",
            $"<CompleteMultipartUpload><Part><PartNumber>1</PartNumber><ETag>{eTag}</ETag></Part></CompleteMultipartUpload>");

        StringAssert.StartsWith(completed, "HTTP/1.1 200 OK\r\n");
    }

    private static string KeysOf(string listing) =>
        string.Join(',', KeyElement().Matches(listing).Select(match => match.Groups[1].Value));

    private static string WithoutRequestId(string response) =>
        response.Replace(S3ServerHarness.RequestIdOf(response), "{RequestId}", StringComparison.Ordinal);

    [GeneratedRegex("<Key>([^<]*)</Key>")]
    private static partial Regex KeyElement();

    [GeneratedRegex("<UploadId>([^<]*)</UploadId>")]
    private static partial Regex UploadIdElement();

    [GeneratedRegex("\r\nETag: (\"[^\"]*\")\r\n")]
    private static partial Regex ETagField();
}
