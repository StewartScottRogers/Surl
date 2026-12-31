namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>precheck</c> against
/// <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0252). The selector skips only case 307 for
/// it. Where <c>ip6-localhost</c> does not resolve, cases 241 and 1083 also skip when they run, so
/// those platforms exclude two more.
/// </summary>
[TestClass]
public sealed class UpstreamTestCasePrecheckSkipCountTests
{
    [TestMethod]
    [DataRow("win-x64", 2)]
    [DataRow("linux-x64", 0)]
    [DataRow("osx-arm64", 2)]
    [DataRow("osx-x64", 2)]
    [DataRow("linux-arm64", 0)]
    [DataRow("win-arm64", 2)]
    public void FindSkipReason_EveryPlatform_SkipsPrecheckAsOftenAsTheGapScriptsExclude(string platform, int skippedWhenRun)
    {
        var skipped = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.Precheck);

        Assert.AreEqual("307", string.Join(' ', skipped.Keys));
        Assert.AreEqual(UnitTestSkippedCases.ExcludedCount(platform, UpstreamTestCaseSkipReasons.Precheck), skipped.Count + skippedWhenRun);
    }
}
