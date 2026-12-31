using System.Text.Json;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Holds what the libtest skip reason counts over the imported upstream test cases against the
/// pins and <c>Gap/Baselines/behaviour-exclusions.json</c> (ADR-0248): where the libtests binary is
/// pinned no case skips <c>libtest</c>, and elsewhere the excluded count is the count the selector
/// gives.
/// </summary>
/// <remarks>Selected from the pins' feature lines; no curl is run and no build need be present.</remarks>
[TestClass]
public sealed class UpstreamTestCaseLibtestSkipCountTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "UpstreamTestCases");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("win-x64")]
    [DataRow("osx-arm64")]
    [DataRow("osx-x64")]
    [DataRow("linux-arm64")]
    [DataRow("win-arm64")]
    public void FindSkipReason_PlatformPinningNoLibtests_SkipsLibTestAsOftenAsTheGapScriptsExclude(string platform)
    {
        Assert.IsFalse(PinsOf(platform).Any(pin => pin.Kind == UpstreamCurlBuildKind.Libtest));

        var skipped = Skips(platform, UpstreamLibtestAvailability.NotPinned, UpstreamTestCaseSkipReasons.LibTest);

        TestContext.WriteLine($"{platform} libtest {skipped.Count}: {string.Join(' ', skipped.Order())}");
        Assert.AreEqual(ExcludedCount(platform), skipped.Count);
    }

    [TestMethod]
    public void FindSkipReason_LinuxX64WithItsLibtests_SkipsNoCaseAsLibTest()
    {
        Assert.IsTrue(PinsOf("linux-x64").Any(pin => pin.Kind == UpstreamCurlBuildKind.Libtest));

        var skipped = Skips("linux-x64", UpstreamLibtestAvailability.Present, UpstreamTestCaseSkipReasons.LibTest);

        Assert.AreEqual(string.Empty, string.Join(' ', skipped.Order()));
        Assert.IsNull(ExcludedCount("linux-x64"));
    }

    // The Debug build has Debug and TrackMemory, so nothing is left for another build (ADR-0245, amendment 1).
    [TestMethod]
    public void FindSkipReason_LinuxX64WithItsDebugBuild_SkipsNoCaseAsDebugBuild()
    {
        var skipped = Skips("linux-x64", UpstreamLibtestAvailability.Present, UpstreamTestCaseSkipReasons.DebugBuild);

        Assert.AreEqual(string.Empty, string.Join(' ', skipped.Order()));
    }

    private static List<PinnedUpstreamCurlBuild> PinsOf(string platform) =>
        UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName)))
            .Where(pin => pin.Platform == platform)
            .ToList();

    // The atMost of the libtest entry that names the platform, or null when no entry does.
    private static int? ExcludedCount(string platform)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), "Gap", "Baselines", "behaviour-exclusions.json")));

        return document.RootElement.GetProperty("exclusions").EnumerateArray()
            .Where(entry => entry.GetProperty("reason").GetString() == UpstreamTestCaseSkipReasons.LibTest
                && entry.GetProperty("platforms").EnumerateArray().Any(named => named.GetString() == platform))
            .Select(entry => (int?)entry.GetProperty("atMost").GetInt32())
            .SingleOrDefault();
    }

    // Each case is read as the platform's reference build reads it, and where the libtests are
    // present as the Debug build does, which is how the conformance run selects them.
    private static List<int> Skips(string platform, UpstreamLibtestAvailability libtests, string reason)
    {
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
        var skipped = new List<int>();

        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root, "data"), "test*"))
        {
            if (int.TryParse(Path.GetFileName(path)["test".Length..], System.Globalization.CultureInfo.InvariantCulture, out var number)
                && TryParse(path, environment) is { } testCase
                && selector.FindSkipReason(number, testCase) == reason)
            {
                skipped.Add(number);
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
