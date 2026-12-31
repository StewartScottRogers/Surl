namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Which upstream test cases are played with the supplementary Debug build of upstream curl instead
/// of the reference build: every case whose <c>&lt;features&gt;</c> list <c>Debug</c> or
/// <c>TrackMemory</c>, which only that build has, on a platform that pins one (ADR-0173 decisions 4
/// and 6, ADR-0245). Every other case stays on its reference build.
/// </summary>
public static class UpstreamTestCaseDebugBuildCases
{
    /// <summary>
    /// Tells whether <paramref name="testCase"/> is played with the Debug build.
    /// </summary>
    /// <param name="testCase">The parsed case.</param>
    /// <param name="debugBuildPinned">Whether the platform pins a Debug build that is present and verified.</param>
    /// <returns><see langword="true"/> for a case listing <c>Debug</c> or <c>TrackMemory</c> when a Debug build is pinned.</returns>
    public static bool UsesDebugBuild(UpstreamTestCase testCase, bool debugBuildPinned)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        return debugBuildPinned && ListsADebugBuildFeature(testCase);
    }

    private static bool ListsADebugBuildFeature(UpstreamTestCase testCase) =>
        (testCase.FindSection("client")?.Parts ?? [])
            .Where(part => part.Name == "features")
            .SelectMany(part => part.Lines)
            .Any(line => line.Trim() is "Debug" or "TrackMemory");
}
