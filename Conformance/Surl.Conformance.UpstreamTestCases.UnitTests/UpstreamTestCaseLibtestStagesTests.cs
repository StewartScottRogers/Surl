namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Derives ADR-0174 decision 5's libtest stages from the imported upstream test cases, so
/// <see cref="UpstreamTestCaseLibtests.AdmittedNumbers"/> cannot drift from them.
/// </summary>
[TestClass]
public sealed class UpstreamTestCaseLibtestStagesTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "UpstreamTestCases");

    private static readonly int[] StageOne = [2402, 2404, 2407, 2502];

    private static readonly HashSet<string> StageTwoServers = new(StringComparer.Ordinal) { "http", "https" };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void AdmittedNumbers_AreStageOneAndEveryImportedHttpAndHttpsLibtestCase()
    {
        var stageTwo = StageTwoNumbers().ToList();

        TestContext.WriteLine($"Stage 2: {stageTwo.Count} cases: {string.Join(", ", stageTwo)}");

        CollectionAssert.AreEqual(
            StageOne.Union(stageTwo).Order().ToList(),
            UpstreamTestCaseLibtests.AdmittedNumbers.Order().ToList(),
            "Derived: " + string.Join(", ", StageOne.Union(stageTwo).Order()));
    }

    private static IEnumerable<int> StageTwoNumbers()
    {
        var environment = new UpstreamTestCaseEnvironment(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["SRCDIR"] = Root, ["CERTDIR"] = "." },
            new HashSet<string>(StringComparer.Ordinal),
            new ImportedFileReader(),
            TimeProvider.System);

        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root, "data"), "test*"))
        {
            if (int.TryParse(Path.GetFileName(path)["test".Length..], System.Globalization.CultureInfo.InvariantCulture, out var number)
                && File.ReadAllText(path).Contains("<tool>", StringComparison.Ordinal)
                && TryParse(path, environment) is { } testCase
                && IsStageTwo(testCase, number))
            {
                yield return number;
            }
        }
    }

    private static bool IsStageTwo(UpstreamTestCase testCase, int number)
    {
        var servers = (testCase.FindPart("client", "server")?.Lines ?? [])
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();

        return UpstreamTestCaseLibtests.ProgramName(testCase, number).StartsWith("lib", StringComparison.Ordinal)
            && servers.Count > 0
            && servers.All(StageTwoServers.Contains);
    }

    // The cases that do not parse are listed in UpstreamTestCaseCorpusTests; none can be admitted.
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
