namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>unittest</c> against
/// <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0253): on every platform the excluded count is
/// the count the selector gives, and each of those cases runs a <c>unit</c> program in place of curl,
/// lists no server and verifies nothing a server would receive.
/// </summary>
[TestClass]
public sealed class UpstreamTestCaseUnitTestSkipCountTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_EveryPlatform_SkipsUnitTestAsOftenAsTheGapScriptsExclude(string platform)
    {
        var skipped = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.UnitTest);

        TestContext.WriteLine($"{platform} unittest {skipped.Count}: {string.Join(' ', skipped.Keys)}");
        Assert.AreEqual(UnitTestSkippedCases.ExcludedCount(platform, UpstreamTestCaseSkipReasons.UnitTest), skipped.Count);
    }

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_CaseSkippedUnitTest_HasNoServerHalf(string platform)
    {
        var served = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.UnitTest)
            .Where(skipped => Lines(skipped.Value, "client", "server").Any(server => server is not "none" and not "file" and not "")
                || (skipped.Value.FindSection("verify")?.Parts ?? []).Any(part => part.Name is "protocol" or "upload" or "proxy"))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', served));
    }

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("linux-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_CaseSkippedUnitTest_RunsAUnitProgramInPlaceOfCurl(string platform)
    {
        var running = UnitTestSkippedCases.Of(platform, UpstreamTestCaseSkipReasons.UnitTest)
            .Where(skipped => !RunsAUnitProgram(skipped.Value))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', running));
    }

    // Runner.pm runs the unit or tool program a case's tool names, and for a case with no tool and the
    // unittest keyword the unit program of the case's number; a perl or shell command is run instead.
    private static bool RunsAUnitProgram(UpstreamTestCase testCase)
    {
        var tools = Lines(testCase, "client", "tool").ToList();
        var scripted = testCase.FindPart("client", "command") is { } command
            && (command.HasAttribute("type", "perl") || command.HasAttribute("type", "shell"));
        var named = tools.Count == 0
            ? Lines(testCase, "info", "keywords").Contains("unittest")
            : tools[0].StartsWith("unit", StringComparison.Ordinal) || tools[0].StartsWith("tool", StringComparison.Ordinal);

        return named && !scripted;
    }

    private static IEnumerable<string> Lines(UpstreamTestCase testCase, string section, string name) =>
        (testCase.FindSection(section)?.Parts ?? [])
            .Where(part => part.Name == name)
            .SelectMany(part => part.Lines)
            .Select(line => line.Trim());
}
