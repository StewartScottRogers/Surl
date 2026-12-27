namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Upstream case 1459 (<c>SFTP with corrupted known_hosts</c>) runs over and over: it once ended with
/// the wrong exit code in 1 of 4 full runs, so one passing run proves little (BL-2351).
/// </summary>
[TestClass]
public sealed class SftpCorruptedKnownHostsCaseRepeatTests
{
    private const int Rounds = 20;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Integration")]
    public async Task RunAllAsync_SftpCorruptedKnownHostsCaseTwentyTimes_EveryRunPasses()
    {
        var pins = UpstreamCurlBuildPins.Parse(
            await File.ReadAllTextAsync(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName), TestContext.CancellationToken));
        var location = new UpstreamCurlLocator(new FileSystemUpstreamCurlFileAccess()).Locate(pins, UpstreamCurlLocator.CurrentPlatform);
        if (!location.IsAvailable)
        {
            Assert.Inconclusive(location.Message);
        }

        var paths = UpstreamTestCasesAgainstSurlTests.TestCaseFiles()
            .Where(path => Path.GetFileName(path) is "test1459")
            .ToList();
        var failures = new List<string>();
        var work = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "upstream-test-case-runs", Path.GetRandomFileName()));
        using var run = new UpstreamTestCasesAgainstSurlTests.CaseRun(location, null, work.FullName, TestContext);
        for (var round = 1; round <= Rounds; round++)
        {
            var results = await run.RunAllAsync(paths);
            Assert.HasCount(1, results);
            if (results.Any(result => result.Outcome != UpstreamTestCaseOutcome.Pass))
            {
                failures.Add($"round {round}: {run.Failures.Format(results)}");
            }

            run.DeleteCaseFolders();
        }

        work.Delete(recursive: true);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }
}
