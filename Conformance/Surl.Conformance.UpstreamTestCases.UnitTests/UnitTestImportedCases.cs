namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// An imported case parsed for selection as the run parses it - a reference pin's features, no
/// <c>SRCDIR</c> - with that pin's selector.
/// </summary>
internal static class UnitTestImportedCases
{
    public static (UpstreamTestCaseSelector Selector, UpstreamTestCase TestCase) For(string platform, int number)
    {
        var pin = PinnedUpstreamCurl.ReferencePins().Single(candidate => candidate.Platform == platform);
        var environment = new UpstreamTestCaseEnvironment(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["CERTDIR"] = "." },
            UpstreamCurlBuildFeatures.For(pin),
            new UnitTestInMemoryTestCaseFileReader(),
            TimeProvider.System);
        var path = Path.Combine(AppContext.BaseDirectory, "UpstreamTestCases", "data", $"test{number}");

        return (
            new UpstreamTestCaseSelector(UpstreamTestCaseSelectionRules.ForBuild(pin, new HashSet<int>(), new HashSet<int>())),
            UpstreamTestCaseParser.Parse(File.ReadAllBytes(path), environment));
    }
}
