using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a fixture over a mounted data directory forgets the accounts a test added (BL-2289, ADR-0195 decisions
/// 3 and 4). One <see cref="SurlServer"/> serves a directory holding one file over <c>http</c> with one configured
/// account. The test adds a second account while serving, the pinned upstream curl, playing the code under test,
/// fetches the file as it with <c>--digest</c>, the test resets only <see cref="StoreKind.Accounts"/>, and the same
/// fetch is refused with HTTP 401 (curl exit 22 under <c>--fail</c>). The configured account is still served and the
/// file is still on disk. Inconclusive, naming the pin, where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInAccountResetRecipeTests
{
    private const string ConfiguredUser = "configured";
    private const string ConfiguredPassword = "configured-secret";
    private const string AddedUser = "added";
    private const string AddedPassword = "added-secret";
    private const string FileName = "kept.txt";
    private const string FileText = "kept on disk\n";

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
    public async Task ResetAsyncOfAccountsOnly_AfterAddingAnAccount_RefusesTheAddedAccountAndServesTheConfiguredOne()
    {
        // Arrange: a server over a data directory with one file and one configured account, and a second account
        // added while it serves.
        var directory = NewDataDirectory();
        await using var server = await StartAsync(directory);
        server.Accounts.Add(AddedUser, AddedPassword);

        // Act: the code under test fetches as the added account, the test resets only the accounts, and the code
        // fetches as the added account and then as the configured one.
        var addedBeforeReset = await FetchAsync(server, AddedUser, AddedPassword);
        await server.ResetAsync([StoreKind.Accounts], TestContext.CancellationToken);
        var addedAfterReset = await FetchAsync(server, AddedUser, AddedPassword);
        var configuredAfterReset = await FetchAsync(server, ConfiguredUser, ConfiguredPassword);

        // Assert: served, then refused with 401 (exit 22), while the configured account is served and the file stays.
        Assert.AreEqual(0, addedBeforeReset.ExitCode, addedBeforeReset.StandardError);
        Assert.AreEqual(FileText, Encoding.UTF8.GetString(addedBeforeReset.StandardOutput));
        Assert.AreEqual(22, addedAfterReset.ExitCode, addedAfterReset.StandardError);
        StringAssert.Contains(addedAfterReset.StandardError, "401");
        Assert.AreEqual(0, configuredAfterReset.ExitCode, configuredAfterReset.StandardError);
        Assert.AreEqual(FileText, Encoding.UTF8.GetString(configuredAfterReset.StandardOutput));
        Assert.AreEqual(FileText, await File.ReadAllTextAsync(Path.Combine(directory, FileName), TestContext.CancellationToken));
    }

    private string NewDataDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("surl-recipe-accounts-").FullName;
        temporaryDirectories.Add(directory);
        File.WriteAllText(Path.Combine(directory, FileName), FileText);
        return directory;
    }

    private Task<SurlServer> StartAsync(string directory)
    {
        var options = new SurlServerOptions { DataDirectory = directory };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Accounts.Add(new SurlAccount(ConfiguredUser, ConfiguredPassword));
        return SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private Task<UpstreamCurlRunResult> FetchAsync(SurlServer server, string user, string password)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == "http");
        return PinnedUpstreamCurl.RunAsync(
            TestContext, "-sS", "--fail", "-m", "20", "--digest", "-u", $"{user}:{password}", $"http://{url.Host}:{url.Port}/{FileName}");
    }
}
