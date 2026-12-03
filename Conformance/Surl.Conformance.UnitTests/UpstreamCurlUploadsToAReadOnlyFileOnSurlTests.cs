namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build uploads to a read-only file in the directory a live, in-process
/// surl serves, over <c>sftp</c>, <c>scp</c>, <c>ftp</c> and <c>tftp</c> with <c>--allow-uploads</c>, and
/// each test pins the exit code curl gives and that the file's bytes are unchanged afterwards. Each
/// test also uploads the same bytes to a writable file beside it and expects exit 0, so no test
/// passes by refusing everything. The file is made read-only on the disk (the read-only attribute on
/// Windows, mode 0444 elsewhere). Inconclusive where no pinned build is installed for the platform.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlUploadsToAReadOnlyFileOnSurlTests
{
    private const string ReadOnlyName = "readonly.txt";
    private const string WritableName = "writable.txt";

    private static readonly byte[] Original = "original\n"u8.ToArray();
    private static readonly byte[] Uploaded = "hello again"u8.ToArray();
    private static readonly Dictionary<string, byte[]> ServedFiles = new()
    {
        [ReadOnlyName] = Original,
        [WritableName] = Original,
    };

    private IsolatedCurlHome curlHome = null!;

    public TestContext TestContext { get; set; } = null!;

    private static string[] SshOptions =>
        ["--throwaway-hostkey", "--user", $"{AccountsFile.User}:{AccountsFile.Password}", "--allow-uploads", "-v"];

    [TestInitialize]
    public void CreateCurlHome() => curlHome = new IsolatedCurlHome();

    [TestCleanup]
    public void DeleteCurlHome() => curlHome.Dispose();

    [TestMethod]
    public async Task Sftp_UploadToAReadOnlyFile_Exits9AndKeepsTheBytes()
    {
        await using var surl = await SurlOnLoopback.StartAsync(
            "sftp", ServedFiles, [], SshOptions, TestContext.CancellationToken);

        await AssertRefusedThenWritableAcceptedAsync(surl, 9, (arguments) => RunOverSshAsync(surl, arguments));
    }

    [TestMethod]
    public async Task Scp_UploadToAReadOnlyFile_Exits25AndKeepsTheBytes()
    {
        await using var surl = await SurlOnLoopback.StartAsync(
            "scp", ServedFiles, [], SshOptions, TestContext.CancellationToken);

        await AssertRefusedThenWritableAcceptedAsync(surl, 25, (arguments) => RunOverSshAsync(surl, arguments));
    }

    [TestMethod]
    public async Task Ftp_UploadToAReadOnlyFile_Exits25AndKeepsTheBytes()
    {
        await using var surl = await SurlOnLoopback.StartAsync(
            "ftp", ServedFiles, [], ["--allow-anonymous", "--allow-uploads"], TestContext.CancellationToken);

        await AssertRefusedThenWritableAcceptedAsync(
            surl, 25, (arguments) => PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", .. arguments]));
    }

    [TestMethod]
    public async Task Tftp_UploadToAReadOnlyFile_Exits69AndKeepsTheBytes()
    {
        await using var surl = await SurlOnLoopback.StartAsync(
            "tftp", ServedFiles, [], ["--allow-uploads"], TestContext.CancellationToken);

        await AssertRefusedThenWritableAcceptedAsync(
            surl, 69, (arguments) => PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", .. arguments]));
    }

    private static void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    private static void MakeWritable(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private async Task AssertRefusedThenWritableAcceptedAsync(
        SurlOnLoopback surl, int expectedExitCode, Func<string[], Task<UpstreamCurlRunResult>> runCurlAsync)
    {
        var upload = await curlHome.WriteFileAsync("up.txt", Uploaded, TestContext.CancellationToken);
        var readOnlyPath = Path.Combine(surl.ServedDirectory!, ReadOnlyName);
        MakeReadOnly(readOnlyPath);
        try
        {
            var refused = await runCurlAsync(["-T", upload, surl.UrlOf(ReadOnlyName)]);
            var accepted = await runCurlAsync(["-T", upload, surl.UrlOf(WritableName)]);

            Assert.AreEqual(expectedExitCode, refused.ExitCode, refused.StandardError);
            CollectionAssert.AreEqual(
                Original, await File.ReadAllBytesAsync(readOnlyPath, TestContext.CancellationToken));
            Assert.AreEqual(0, accepted.ExitCode, accepted.StandardError);
            CollectionAssert.AreEqual(
                Uploaded,
                await File.ReadAllBytesAsync(Path.Combine(surl.ServedDirectory!, WritableName), TestContext.CancellationToken));
        }
        finally
        {
            MakeWritable(readOnlyPath);
        }
    }

    private Task<UpstreamCurlRunResult> RunOverSshAsync(SurlOnLoopback surl, string[] arguments) =>
        PinnedUpstreamCurlOverSsh.RunAsync(
            TestContext,
            curlHome,
            surl,
            [
                "--hostpubsha256",
                SshLogNotes.HostKeySha256(surl.Log, "ssh-rsa"),
                "-u",
                $"{AccountsFile.User}:{AccountsFile.Password}",
                .. arguments,
            ]);
}
