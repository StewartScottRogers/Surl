namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>postcheck</c> against <c>Gap/Baselines/behaviour-exclusions.json</c>
/// (ADR-0251): on every platform the excluded count is the count the selector gives, and none of
/// those cases lists a server or verifies anything a server would receive.
/// </summary>
[TestClass]
public sealed class UpstreamTestCasePostcheckSkipCountTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_EveryPlatform_SkipsPostcheckAsOftenAsTheGapScriptsExclude(string platform)
    {
        var skipped = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.Postcheck);

        TestContext.WriteLine($"{platform} postcheck {skipped.Count}: {string.Join(' ', skipped.Keys)}");
        Assert.AreEqual(UnitTestSkippedCases.ExcludedCount(platform, UpstreamTestCaseSkipReasons.Postcheck), skipped.Count);
    }

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_CaseSkippedPostcheck_GivesAServerNothingToAnswer(string platform)
    {
        var served = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.Postcheck)
            .Where(skipped => skipped.Value.FindPart("client", "server") is not null
                || (skipped.Value.FindSection("verify")?.Parts ?? [])
                    .Any(part => part.Name is "protocol" or "upload" or "proxy"))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', served));
    }
}
