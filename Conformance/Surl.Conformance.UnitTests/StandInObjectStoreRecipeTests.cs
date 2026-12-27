using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a test suite uses one <see cref="SurlServer"/> as the object store behind the code it tests (BL-3038).
/// The server runs <c>s3</c>, <c>ftp</c>, <c>sftp</c> and <c>http</c> over one content store, and a bucket is a
/// top-level folder of it. The pinned upstream curl plays the code under test, signing its S3 requests with
/// <c>--aws-sigv4</c> (<c>-k</c>: the certificate and the host key are throwaways). Expected S3 answers are those
/// of the Amazon S3 API Reference, as ADR-0108 cites it. Inconclusive where no pinned build is installed, or
/// where the pinned build lists no SFTP.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInObjectStoreRecipeTests
{
    private const string AccessKey = "AKIDSURLRECIPETEST";
    private const string SecretKey = "made-up-secret-for-this-recipe";
    private const string WrongSecretKey = "not-the-secret-of-that-access-key";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    /// <summary>Every byte value once, so a changed line ending or encoding cannot pass the comparison.</summary>
    private static readonly byte[] Content = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();

    private readonly List<string> temporaryDirectories = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteTemporaryDirectories()
    {
        foreach (var directory in temporaryDirectories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadOverS3_ThenFetchOverHttpFtpAndSftp_ReturnsTheUploadedBytes()
    {
        // Arrange: one server with the bucket photos, made by an upload over FTP, and a file to upload.
        await using var server = await StartAsync();
        var file = await WriteUploadFileAsync();
        await MakeBucketOverFtpAsync(server, file);

        // Act: the code under test puts an object; it is then read back over three other protocols.
        var uploaded = await RunSignedAsync(SecretKey, "-T", file, UrlOf(server, "s3", "/photos/up.bin"));
        var overHttp = await PinnedUpstreamCurl.RunAsync(TestContext, "-sS", UrlOf(server, "http", "/photos/up.bin"));
        var overFtp = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-u", $"{AccessKey}:{SecretKey}", UrlOf(server, "ftp", "/photos/up.bin"));
        var (overSftp, _) = await PinnedUpstreamCurlOverSsh.RunRerunningOnceOnKeyExchangeDefectAsync(
            TestContext,
            () => PinnedUpstreamCurl.RunReferenceForProtocolAsync(
                TestContext, "sftp", "-sS", "-k", "-u", $"{AccessKey}:{SecretKey}", UrlOf(server, "sftp", "/photos/up.bin")));

        // Assert: PutObject answered with no body, and all three reads are byte for byte the upload.
        Assert.AreEqual(0, uploaded.ExitCode, uploaded.StandardError);
        Assert.IsEmpty(uploaded.StandardOutput);
        var request = Encoding.ASCII.GetString(server.FindExchanges(new SurlEventQuery { Scheme = "s3" }).Single().Received);
        StringAssert.StartsWith(request, "PUT /photos/up.bin HTTP/1.1\r\n");
        StringAssert.Contains(request, $"Authorization: AWS4-HMAC-SHA256 Credential={AccessKey}/");
        AssertReturnedTheContent(overHttp);
        AssertReturnedTheContent(overFtp);
        AssertReturnedTheContent(overSftp);
    }

    [TestMethod]
    public async Task UploadOverFtp_ThenFetchOverS3_ReturnsTheUploadedBytes()
    {
        // Arrange: one server and a file to upload.
        await using var server = await StartAsync();
        var file = await WriteUploadFileAsync();

        // Act: the file arrives over FTP, and the code under test gets it as an object.
        await MakeBucketOverFtpAsync(server, file);
        var fetched = await RunSignedAsync(SecretKey, UrlOf(server, "s3", "/photos/seed.bin"));

        // Assert: GetObject returns the bytes FTP took.
        AssertReturnedTheContent(fetched);
    }

    [TestMethod]
    public async Task UploadOverS3WithAWrongSecretKey_IsSignatureDoesNotMatchAndStoresNothing()
    {
        // Arrange: one server with the bucket photos.
        await using var server = await StartAsync();
        var file = await WriteUploadFileAsync();
        await MakeBucketOverFtpAsync(server, file);

        // Act: the code under test signs with the wrong secret (-i shows the status line).
        var refused = await RunSignedAsync(WrongSecretKey, "-i", "-T", file, UrlOf(server, "s3", "/photos/refused.bin"));
        var fetched = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "-o", Path.Combine(NewTemporaryDirectory(), "answer"), "-w", "%{http_code}",
            UrlOf(server, "http", "/photos/refused.bin"));

        // Assert: the S3 error for a signature that does not verify, and no object.
        Assert.AreEqual(0, refused.ExitCode, refused.StandardError);
        var answer = Encoding.ASCII.GetString(refused.StandardOutput);
        StringAssert.Contains(answer, "HTTP/1.1 403 ");
        StringAssert.Contains(answer, "<Code>SignatureDoesNotMatch</Code>");
        Assert.AreEqual(0, fetched.ExitCode, fetched.StandardError);
        Assert.AreEqual("404", Encoding.ASCII.GetString(fetched.StandardOutput));
    }

    private static void AssertReturnedTheContent(UpstreamCurlRunResult fetched)
    {
        Assert.AreEqual(0, fetched.ExitCode, fetched.StandardError);
        CollectionAssert.AreEqual(Content, fetched.StandardOutput);
    }

    private static string UrlOf(SurlServer server, string scheme, string path)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == scheme);
        var curlScheme = scheme == "s3" ? "https" : scheme;
        return $"{curlScheme}://{url.Host}:{url.Port}{path}";
    }

    private Task<UpstreamCurlRunResult> RunSignedAsync(string secretKey, params string[] arguments) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext,
            ["-sS", "-k", "--aws-sigv4", "aws:amz:us-east-1:s3", "-u", $"{AccessKey}:{secretKey}", .. arguments]);

    /// <summary>Uploads <paramref name="file"/> as <c>photos/seed.bin</c> over FTP, which makes the bucket.</summary>
    private async Task MakeBucketOverFtpAsync(SurlServer server, string file)
    {
        var seeded = await PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--ftp-create-dirs", "-u", $"{AccessKey}:{SecretKey}", "-T", file,
            UrlOf(server, "ftp", "/photos/seed.bin"));
        Assert.AreEqual(0, seeded.ExitCode, seeded.StandardError);
        await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.StoreChanged, Store = StoreKind.Content },
            WaitLimit,
            TestContext.CancellationToken);
    }

    private Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions
        {
            RecordExchanges = true,
            AllowUploads = true,
            AllowAnonymous = true,
            SelfSigned = true,
            ThrowawayHostKey = true,
            AreExtensionsTurnedOn = true,
        };
        foreach (var scheme in new[] { "s3", "ftp", "sftp", "http" })
        {
            options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        }

        options.Accounts.Add(new SurlAccount(AccessKey, SecretKey));
        return SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private async Task<string> WriteUploadFileAsync()
    {
        var path = Path.Combine(NewTemporaryDirectory(), "upload.bin");
        await File.WriteAllBytesAsync(path, Content, TestContext.CancellationToken);
        return path;
    }

    private string NewTemporaryDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("surl-recipe-object-store-").FullName;
        temporaryDirectories.Add(directory);
        return directory;
    }
}
