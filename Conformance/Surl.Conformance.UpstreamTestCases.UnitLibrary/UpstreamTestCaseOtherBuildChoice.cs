namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Chooses another pinned build of the reference release to play a case the reference build skips
/// for a feature it lacks, or for one it has and the case rules out (ADR-0247).
/// </summary>
public static class UpstreamTestCaseOtherBuildChoice
{
    /// <summary>
    /// Finds the first of <paramref name="otherBuilds"/> that can run a case the reference build
    /// skips as <c>feature-missing:</c>.
    /// </summary>
    /// <typeparam name="TBuild">What the caller knows a build by.</typeparam>
    /// <param name="referenceSkipReason">Why the reference build skips the case, or <see langword="null"/> when it runs it.</param>
    /// <param name="otherBuilds">The platform's other builds of the reference release, in pin order.</param>
    /// <param name="findSkipReason">Why a build skips the case, or <see langword="null"/> when it runs it.</param>
    /// <returns>
    /// The first build that runs the case, or <see langword="null"/> when the reference build runs
    /// it, skips it for another reason, or no other build runs it.
    /// </returns>
    public static TBuild? FindBuildThatRunsIt<TBuild>(
        string? referenceSkipReason, IEnumerable<TBuild> otherBuilds, Func<TBuild, string?> findSkipReason)
        where TBuild : class
    {
        ArgumentNullException.ThrowIfNull(otherBuilds);
        ArgumentNullException.ThrowIfNull(findSkipReason);

        return referenceSkipReason?.StartsWith(UpstreamTestCaseSkipReasons.FeatureMissing(string.Empty), StringComparison.Ordinal) is true
            ? otherBuilds.FirstOrDefault(build => findSkipReason(build) is null)
            : null;
    }
}
