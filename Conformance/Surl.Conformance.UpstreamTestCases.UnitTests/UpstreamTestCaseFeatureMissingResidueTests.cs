using System.Globalization;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Which cases stay skipped <c>feature-missing:</c> on each platform once every pinned build of the
/// release has had its turn (ADR-0247): the cases <c>Gap/Baselines/behaviour-exclusions.json</c>
/// excludes, so its counts stay true to the pins and the imported cases.
/// </summary>
/// <remarks>Selected from the pins' feature lines; no curl is run and no build need be present.</remarks>
[TestClass]
public sealed class UpstreamTestCaseFeatureMissingResidueTests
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
    public void FindSkipReason_EveryPinnedBuildOfThePlatform_LeavesTheExcludedCountFeatureMissing(string platform)
    {
        var pins = UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName))).Where(pin => pin.Platform == platform && pin.Kind == UpstreamCurlBuildKind.Curl).ToList();
        var reference = new Build(pins.Single(pin => pin.Role == UpstreamCurlBuildRole.Reference), UpstreamLibtestAvailability.NotPinned);
        var debugPin = pins.SingleOrDefault(pin => pin.Features.Contains("Debug"));
        var libtests = platform == "linux-x64" ? UpstreamLibtestAvailability.Present : UpstreamLibtestAvailability.NotPinned;
        var debug = debugPin is null ? null : new Build(debugPin, libtests);
        var others = pins.Where(pin => pin != reference.Pin && pin != debugPin && pin.Version.Contains("libcurl/8.21.0 ", StringComparison.Ordinal))
            .Select(pin => new Build(pin, UpstreamLibtestAvailability.NotPinned))
            .ToList();
        var residue = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root, "data"), "test*"))
        {
            if (!int.TryParse(Path.GetFileName(path)["test".Length..], CultureInfo.InvariantCulture, out var number))
            {
                continue;
            }

            if (FindFeatureMissing(number, File.ReadAllBytes(path), reference, debug, others) is { } reason)
            {
                residue.TryAdd(reason, []);
                residue[reason].Add(number);
            }
        }

        foreach (var (reason, numbers) in residue)
        {
            TestContext.WriteLine($"{platform} {reason} {numbers.Count}: {string.Join(' ', numbers.Order())}");
        }

        Assert.AreEqual(ExcludedCount(platform), residue.Values.Sum(numbers => numbers.Count));
    }

    private static int ExcludedCount(string platform) => platform switch
    {
        "win-x64" => 116,
        "linux-x64" => 71,
        "win-arm64" => 127,
        _ => 16,
    };

    private static string? FindFeatureMissing(int number, byte[] source, Build reference, Build? debug, List<Build> others)
    {
        UpstreamTestCase selected;
        var build = reference;
        try
        {
            selected = reference.Parse(source);
            if (debug is not null && (UpstreamTestCaseLibtests.IsLibtestProgram(UpstreamTestCaseLibtests.ProgramName(selected, number)) || UpstreamTestCaseDebugBuildCases.UsesDebugBuild(selected, true)))
            {
                build = debug;
                selected = debug.Parse(source);
            }
        }
        catch (UpstreamTestCaseFormatException)
        {
            return null;
        }

        var reason = build.Selector.FindSkipReason(number, selected);
        if (build == reference && UpstreamTestCaseOtherBuildChoice.FindBuildThatRunsIt(reason, others, other => other.Selector.FindSkipReason(number, other.Parse(source))) is not null)
        {
            return null;
        }

        return reason?.StartsWith(UpstreamTestCaseSkipReasons.FeatureMissing(string.Empty), StringComparison.Ordinal) is true ? reason : null;
    }

    private sealed class Build
    {
        private readonly IReadOnlySet<string> features;

        public Build(PinnedUpstreamCurlBuild pin, UpstreamLibtestAvailability libtests)
        {
            Pin = pin;
            features = UpstreamCurlBuildFeatures.For(pin);
            var disabled = UpstreamTestCaseDisabledList.Parse(File.ReadAllBytes(Path.Combine(Root, "data", "DISABLED")), Environment());
            Selector = new UpstreamTestCaseSelector(
                UpstreamTestCaseSelectionRules.ForBuild(pin, disabled, UpstreamTestCasePassRateStatementTests.CommittedExclusions()) with { Libtests = libtests });
        }

        public PinnedUpstreamCurlBuild Pin { get; }

        public UpstreamTestCaseSelector Selector { get; }

        public UpstreamTestCase Parse(byte[] source) => UpstreamTestCaseParser.Parse(source, Environment());

        private UpstreamTestCaseEnvironment Environment() => new(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["CERTDIR"] = "." },
            features,
            new ImportedFileReader(),
            TimeProvider.System);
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
