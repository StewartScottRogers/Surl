using System.Text.Json;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The imported cases one platform skips for one reason, and the count of them that
/// <c>Gap/Baselines/behaviour-exclusions.json</c> excludes.
/// </summary>
/// <remarks>Selected from the pins' feature lines; no curl is run and no build need be present.</remarks>
internal static class UnitTestSkippedCases
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "UpstreamTestCases");

    /// <summary>
    /// The <c>atMost</c> of the exclusion entry for <paramref name="reason"/> that names the platform,
    /// or <see langword="null"/> when no entry does.
    /// </summary>
    public static int? ExcludedCount(string platform, string reason)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), "Gap", "Baselines", "behaviour-exclusions.json")));

        return document.RootElement.GetProperty("exclusions").EnumerateArray()
            .Where(entry => entry.GetProperty("reason").GetString() == reason
                && entry.GetProperty("platforms").EnumerateArray().Any(named => named.GetString() == platform))
            .Select(entry => (int?)entry.GetProperty("atMost").GetInt32())
            .SingleOrDefault();
    }

    /// <summary>
    /// The cases <paramref name="platform"/> skips for <paramref name="reason"/>. Each case is read as
    /// the platform's reference build reads it, and where the libtests are present as the Debug build
    /// does, which is how the conformance run selects them.
    /// </summary>
    public static SortedDictionary<int, UpstreamTestCase> Of(string platform, string reason)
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
                && selector.FindSkipReason(number, testCase) == reason)
            {
                skipped.Add(number, testCase);
            }
        }

        return skipped;
    }

    private static List<PinnedUpstreamCurlBuild> PinsOf(string platform) =>
        UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName)))
            .Where(pin => pin.Platform == platform)
            .ToList();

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
