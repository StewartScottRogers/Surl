namespace Surl.Conformance;

/// <summary>
/// Runs the pinned upstream curl build against a live <c>surl scp://</c> or <c>sftp://</c> with
/// <c>-sS</c>, <c>HOME</c> and <c>USERPROFILE</c> pointed at an <see cref="IsolatedCurlHome"/>
/// (ADR-0051 decision 8), and, when curl exits other than 0, surl's log written to the test's
/// log beside curl's result, so a failed exchange shows both sides. It also holds the one rerun
/// every such run gets: a run that ends in the failure <see cref="Libssh2KeyExchangeDefect"/>
/// recognises, the Windows x64 reference build's own, is made once more (ADR-0062).
/// </summary>
internal static class PinnedUpstreamCurlOverSsh
{
    /// <summary>Runs the pinned build with <c>-sS</c> and <paramref name="arguments"/>.</summary>
    public static async Task<UpstreamCurlRunResult> RunAsync(
        TestContext testContext, IsolatedCurlHome curlHome, SurlOnLoopback surl, params string[] arguments)
    {
        var (result, _) = await RunRerunningOnceOnKeyExchangeDefectAsync(
            testContext,
            () => PinnedUpstreamCurl.RunWithEnvironmentAsync(testContext, curlHome.Environment, ["-sS", .. arguments]));

        if (result.ExitCode != 0)
        {
            testContext.WriteLine($"curl's stderr: {result.StandardError}");
            testContext.WriteLine($"surl's log:\n{surl.Log}");
        }

        return result;
    }

    /// <summary>
    /// Makes the run <paramref name="runCurlAsync"/> makes of this platform's reference build, and
    /// makes it once more when it ends in libssh2's key exchange defect on the win-x64 build.
    /// </summary>
    /// <returns>The last run's result, and whether it took a second run.</returns>
    public static Task<(UpstreamCurlRunResult Result, bool WasRerun)> RunRerunningOnceOnKeyExchangeDefectAsync(
        TestContext testContext, Func<Task<UpstreamCurlRunResult>> runCurlAsync) =>
        RunRerunningOnceOnKeyExchangeDefectAsync(testContext, UpstreamCurlLocator.CurrentPlatform, runCurlAsync);

    /// <summary>
    /// As <see cref="RunRerunningOnceOnKeyExchangeDefectAsync(TestContext, Func{Task{UpstreamCurlRunResult}})"/>,
    /// for a run of the reference build pinned for <paramref name="platform"/>.
    /// </summary>
    public static async Task<(UpstreamCurlRunResult Result, bool WasRerun)> RunRerunningOnceOnKeyExchangeDefectAsync(
        TestContext testContext, string platform, Func<Task<UpstreamCurlRunResult>> runCurlAsync)
    {
        var result = await runCurlAsync();
        if (!Libssh2KeyExchangeDefect.Matches(platform == "win-x64", result.ExitCode, result.StandardError))
        {
            return (result, false);
        }

        testContext.WriteLine($"curl failed with libssh2's \"{Libssh2KeyExchangeDefect.Message}\" (ADR-0062); running it once more.");
        return (await runCurlAsync(), true);
    }
}
