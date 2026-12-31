namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>perl-command</c> against
/// <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0250): on every platform the excluded count is
/// the count the selector gives, and none of those cases lists a server or verifies anything a server
/// would receive.
/// </summary>
[TestClass]
public sealed class UpstreamTestCasePerlCommandSkipCountTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_EveryPlatform_SkipsPerlCommandAsOftenAsTheGapScriptsExclude(string platform)
    {
        var skipped = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.PerlCommand);

        TestContext.WriteLine($"{platform} perl-command {skipped.Count}: {string.Join(' ', skipped.Keys)}");
        Assert.AreEqual(UnitTestSkippedCases.ExcludedCount(platform, UpstreamTestCaseSkipReasons.PerlCommand), skipped.Count);
    }

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_CaseSkippedPerlCommand_HasNoServerHalf(string platform)
    {
        var served = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.PerlCommand)
            .Where(skipped => (skipped.Value.FindSection("client")?.Parts ?? []).Any(part => part.Name == "server")
                || (skipped.Value.FindSection("verify")?.Parts ?? []).Any(part => part.Name is "protocol" or "upload" or "proxy"))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', served));
    }
}
