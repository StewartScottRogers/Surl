namespace Surl.Conformance;

/// <summary>
/// The pinned upstream curl build uploads to a read-only file in the directory a live, in-process
/// surl serves, over <c>sftp</c>, <c>scp</c>, <c>ftp</c>, <c>tftp</c>, <c>smb</c> and HTTP (1.1, 2 and 3) with <c>--allow-uploads</c>, and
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
    private const string SmbAccount = "alice:secret";

    // stunnel/static-curl's build of upstream curl's tag 8.21.0 (ADR-0030, ADR-0081, ADR-0082).
    private const string StaticWindowsBuildSha256 = "589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648";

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

    [TestMethod]
    public async Task Http1_UploadToAReadOnlyFile_Answers403AndKeepsTheBytes()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await SurlOnLoopback.StartAsync(
            "https", ServedFiles, [], ["--self-signed", "--allow-uploads", "--user-file", accounts.Path], TestContext.CancellationToken);

        await AssertHttpRefusedThenWritableAcceptedAsync(
            surl, ["-k", "--http1.1"], 0, (arguments) => PinnedUpstreamCurl.RunAsync(TestContext, arguments));
    }

    [TestMethod]
    public async Task Http1WithFail_UploadToAReadOnlyFile_Exits22AndKeepsTheBytes()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await SurlOnLoopback.StartAsync(
            "https", ServedFiles, [], ["--self-signed", "--allow-uploads", "--user-file", accounts.Path], TestContext.CancellationToken);

        await AssertHttpRefusedThenWritableAcceptedAsync(
            surl, ["-k", "--http1.1", "--fail"], 22, (arguments) => PinnedUpstreamCurl.RunAsync(TestContext, arguments));
    }

    [TestMethod]
    public async Task Http2_UploadToAReadOnlyFile_Answers403AndKeepsTheBytes()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await SurlOnLoopback.StartAsync(
            "https", ServedFiles, [], ["--self-signed", "--allow-uploads", "--user-file", accounts.Path], TestContext.CancellationToken);

        await AssertHttpRefusedThenWritableAcceptedAsync(
            surl, ["-k", "--http2"], 0, (arguments) => RunHttp2Or3Async(arguments));
    }

    [TestMethod]
    public async Task Http3_UploadToAReadOnlyFile_Answers403AndKeepsTheBytes()
    {
        using var accounts = await AccountsFile.WriteAsync(TestContext.CancellationToken);
        await using var surl = await SurlOnLoopback.StartAsync(
            "https",
            ServedFiles,
            [],
            ["--self-signed", "--http3", "--allow-uploads", "--user-file", accounts.Path],
            TestContext.CancellationToken);

        await AssertHttpRefusedThenWritableAcceptedAsync(
            surl, ["-k", "--http3-only"], 0, (arguments) => RunHttp2Or3Async(arguments));
    }

    [TestMethod]
    public async Task Smb_UploadToAReadOnlyFile_Exits9AndKeepsTheBytes()
    {
        var served = new Dictionary<string, byte[]>
        {
            [$"files/{ReadOnlyName}"] = Original,
            [$"files/{WritableName}"] = Original,
        };
        await using var surl = await SurlOnLoopback.StartAsync(
            "smb",
            served,
            ["files"],
            ["--auth", "ntlmv1", "-u", SmbAccount, "--allow-uploads"],
            TestContext.CancellationToken);

        var upload = await curlHome.WriteFileAsync("up.txt", Uploaded, TestContext.CancellationToken);
        var readOnlyPath = Path.Combine(surl.ServedDirectory!, "files", ReadOnlyName);
        MakeReadOnly(readOnlyPath);
        try
        {
            var refused = await RunSmbAsync("-T", upload, surl.UrlOf($"files/{ReadOnlyName}"));
            var accepted = await RunSmbAsync("-T", upload, surl.UrlOf($"files/{WritableName}"));

            Assert.AreEqual(9, refused.ExitCode, refused.StandardError);
            CollectionAssert.AreEqual(
                Original, await File.ReadAllBytesAsync(readOnlyPath, TestContext.CancellationToken));
            Assert.AreEqual(0, accepted.ExitCode, accepted.StandardError);
            CollectionAssert.AreEqual(
                Uploaded,
                await File.ReadAllBytesAsync(
                    Path.Combine(surl.ServedDirectory!, "files", WritableName), TestContext.CancellationToken));
        }
        finally
        {
            MakeWritable(readOnlyPath);
        }
    }

    private static string NullDevice => OperatingSystem.IsWindows() ? "NUL" : "/dev/null";

    private Task<UpstreamCurlRunResult> RunSmbAsync(params string[] arguments) =>
        PinnedUpstreamCurl.RunForProtocolAsync(TestContext, "smb", ["-sS", "-m", "20", "-u", SmbAccount, .. arguments]);

    // HTTP/2 and HTTP/3 need a build with the feature: the static 8.21.0 build on Windows (ADR-0081,
    // ADR-0082), the reference builds elsewhere.
    private Task<UpstreamCurlRunResult> RunHttp2Or3Async(string[] arguments) =>
        OperatingSystem.IsWindows()
            ? PinnedUpstreamCurl.RunSupplementaryBuildAsync(TestContext, StaticWindowsBuildSha256, arguments)
            : PinnedUpstreamCurl.RunAsync(TestContext, arguments);

    private async Task AssertHttpRefusedThenWritableAcceptedAsync(
        SurlOnLoopback surl,
        string[] versionArguments,
        int expectedRefusedExitCode,
        Func<string[], Task<UpstreamCurlRunResult>> runCurlAsync)
    {
        var upload = await curlHome.WriteFileAsync("up.txt", Uploaded, TestContext.CancellationToken);
        var readOnlyPath = Path.Combine(surl.ServedDirectory!, ReadOnlyName);
        MakeReadOnly(readOnlyPath);
        try
        {
            string[] Arguments(string name) =>
            [
                "-sS", "-m", "20", .. versionArguments,
                "-u", $"{AccountsFile.User}:{AccountsFile.Password}",
                "-T", upload, "-o", NullDevice, "-w", "%{response_code}", surl.UrlOf(name),
            ];

            var refused = await runCurlAsync(Arguments(ReadOnlyName));
            var accepted = await runCurlAsync(Arguments(WritableName));

            Assert.AreEqual(expectedRefusedExitCode, refused.ExitCode, System.Text.Encoding.ASCII.GetString(refused.StandardOutput) + refused.StandardError);
            if (expectedRefusedExitCode == 0)
            {
                CollectionAssert.AreEqual("403"u8.ToArray(), refused.StandardOutput, refused.StandardError);
            }

            CollectionAssert.AreEqual(
                Original, await File.ReadAllBytesAsync(readOnlyPath, TestContext.CancellationToken));
            Assert.AreEqual(0, accepted.ExitCode, accepted.StandardError);
            CollectionAssert.AreEqual("204"u8.ToArray(), accepted.StandardOutput, accepted.StandardError);
            CollectionAssert.AreEqual(
                Uploaded,
                await File.ReadAllBytesAsync(Path.Combine(surl.ServedDirectory!, WritableName), TestContext.CancellationToken));
        }
        finally
        {
            MakeWritable(readOnlyPath);
        }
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
