using System.Text.Json;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds the cases skipped <c>no-server-half</c> against
/// <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0249): on every platform the excluded count is
/// the count the selector gives, and none of those cases verifies anything a server would receive.
/// </summary>
/// <remarks>Selected from the pins' feature lines; no curl is run and no build need be present.</remarks>
[TestClass]
public sealed class UpstreamTestCaseNoServerHalfSkipCountTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "UpstreamTestCases");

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
        var skipped = SkippedNoServerHalf(platform);

        TestContext.WriteLine($"{platform} no-server-half {skipped.Count}: {string.Join(' ', skipped.Keys)}");
        Assert.AreEqual(ExcludedCount(platform), skipped.Count);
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
        var verifying = SkippedNoServerHalf(platform)
            .Where(skipped => (skipped.Value.FindSection("verify")?.Parts ?? [])
                .Any(part => part.Name is "protocol" or "upload" or "proxy"))
            .Select(skipped => skipped.Key);

        Assert.AreEqual(string.Empty, string.Join(' ', verifying));
    }

    private static List<PinnedUpstreamCurlBuild> PinsOf(string platform) =>
        UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName)))
            .Where(pin => pin.Platform == platform)
            .ToList();

    // The atMost of the no-server-half entry that names the platform, or null when no entry does.
    private static int? ExcludedCount(string platform)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), "Gap", "Baselines", "behaviour-exclusions.json")));

        return document.RootElement.GetProperty("exclusions").EnumerateArray()
            .Where(entry => entry.GetProperty("reason").GetString() == UpstreamTestCaseSkipReasons.NoServerHalf
                && entry.GetProperty("platforms").EnumerateArray().Any(named => named.GetString() == platform))
            .Select(entry => (int?)entry.GetProperty("atMost").GetInt32())
            .SingleOrDefault();
    }

    // Each case is read as the platform's reference build reads it, and where the libtests are
    // present as the Debug build does, which is how the conformance run selects them.
    private static SortedDictionary<int, UpstreamTestCase> SkippedNoServerHalf(string platform)
    {
        var libtests = PinsOf(platform).Any(pin => pin.Kind == UpstreamCurlBuildKind.Libtest)
            ? UpstreamLibtestAvailability.Present
            : UpstreamLibtestAvailability.NotPinned;
        var pin = PinsOf(platform).Single(build => build.Kind == UpstreamCurlBuildKind.Curl
            && (libtests == UpstreamLibtestAvailability.Present ? build.Features.Contains("Debug") : build.Role == UpstreamCurlBuildRole.Reference));
        var environment = new UpstreamTestCaseEnvironment(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["CERTDIR"] = "." },
            UpstreamCurlBuildFeatures.For(pin),
            new ImportedFileReader(),
            TimeProvider.System);
        var disabled = UpstreamTestCaseDisabledList.Parse(File.ReadAllBytes(Path.Combine(Root, "data", "DISABLED")), environment);
        var selector = new UpstreamTestCaseSelector(
            UpstreamTestCaseSelectionRules.ForBuild(pin, disabled, UpstreamTestCasePassRateStatementTests.CommittedExclusions()) with { Libtests = libtests });
        var skipped = new SortedDictionary<int, UpstreamTestCase>();

        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root, "data"), "test*"))
        {
            if (int.TryParse(Path.GetFileName(path)["test".Length..], System.Globalization.CultureInfo.InvariantCulture, out var number)
                && TryParse(path, environment) is { } testCase
                && selector.FindSkipReason(number, testCase) == UpstreamTestCaseSkipReasons.NoServerHalf)
            {
                skipped.Add(number, testCase);
            }
        }

        return skipped;
    }

    // The cases that do not parse are listed in UpstreamTestCaseCorpusTests.
    private static UpstreamTestCase? TryParse(string path, UpstreamTestCaseEnvironment environment)
    {
        try
        {
            return UpstreamTestCaseParser.Parse(File.ReadAllBytes(path), environment);
        }
        catch (UpstreamTestCaseFormatException)
        {
            return null;
        }
    }

    private sealed class ImportedFileReader : IUpstreamTestCaseFileReader
    {
        public byte[] ReadAllBytes(string path)
        {
            var resolved = Path.Combine(Root, path);
            return File.Exists(resolved) ? File.ReadAllBytes(resolved) : [];
        }
    }
}
