namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Upstream cases 841, 1847 and 3206 (a custom IMAP <c>FETCH</c> answered with a literal) run over
/// and over: whether curl sends its <c>LOGOUT</c> depends on when the tagged completion arrives, so
/// one passing run proves little (BL-2337).
/// </summary>
[TestClass]
public sealed class ImapCustomFetchCasesRepeatTests
{
    private const int Rounds = 20;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Integration")]
    public async Task RunAllAsync_ImapCustomFetchCasesTwentyTimes_EveryRunPasses()
    {
        var pins = UpstreamCurlBuildPins.Parse(
            await File.ReadAllTextAsync(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName), TestContext.CancellationToken));
        var location = new UpstreamCurlLocator(new FileSystemUpstreamCurlFileAccess()).Locate(pins, UpstreamCurlLocator.CurrentPlatform);
        if (!location.IsAvailable)
        {
            Assert.Inconclusive(location.Message);
        }

        var paths = UpstreamTestCasesAgainstSurlTests.TestCaseFiles()
            .Where(path => Path.GetFileName(path) is "test841" or "test1847" or "test3206")
            .ToList();
        var failures = new List<string>();
        var work = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "upstream-test-case-runs", Path.GetRandomFileName()));
        using var run = new UpstreamTestCasesAgainstSurlTests.CaseRun(location, null, work.FullName, TestContext);
        for (var round = 1; round <= Rounds; round++)
        {
            var results = await run.RunAllAsync(paths);
            Assert.HasCount(3, results);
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
