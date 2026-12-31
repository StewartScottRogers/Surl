namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>no-server-half</c> against
/// <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0249): on every platform the excluded count is
/// the count the selector gives, and none of those cases verifies anything a server would receive.
/// </summary>
[TestClass]
public sealed class UpstreamTestCaseNoServerHalfSkipCountTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_EveryPlatform_SkipsNoServerHalfAsOftenAsTheGapScriptsExclude(string platform)
    {
        var skipped = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.NoServerHalf);

        TestContext.WriteLine($"{platform} no-server-half {skipped.Count}: {string.Join(' ', skipped.Keys)}");
        Assert.AreEqual(UnitTestSkippedCases.ExcludedCount(platform, UpstreamTestCaseSkipReasons.NoServerHalf), skipped.Count);
    }

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_CaseSkippedNoServerHalf_VerifiesNothingAServerWouldReceive(string platform)
    {
        var verifying = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.NoServerHalf)
            .Where(skipped => (skipped.Value.FindSection("verify")?.Parts ?? [])
                .Any(part => part.Name is "protocol" or "upload" or "proxy"))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', verifying));
    }
}
