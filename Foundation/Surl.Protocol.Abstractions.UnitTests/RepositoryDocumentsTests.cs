namespace Surl.Protocol.Abstractions;

/// <summary>
/// Holds the repository's documents to what is there (NFR-002): every relative link names a file
/// that exists with that case, every decision record is in the index, and every test named in
/// <c>Documentation/Conformance</c> or <c>Documentation/Product</c> is declared by a test project.
/// Every Markdown file of the checkout is read, tracked or not, except the task board, the root <c>data</c> folder, upstream
/// curl's test data and nested checkouts.
/// </summary>
[TestClass]
public sealed class RepositoryDocumentsTests
{
    private const string Decisions = "Documentation/Planning/Decisions";

    private static readonly string Root = ProtocolIsolationTests.RepositoryRoot();

    private static readonly IReadOnlyList<string> Files = RepositoryDocuments.Files(Root);

    [TestMethod]
    public void EveryDocument_EachRelativeLink_NamesAFileThatExists()
    {
        var listings = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var broken = Documents(string.Empty)
            .SelectMany(document => RepositoryDocuments.RelativeLinkTargets(Read(document))
                .Where(target => !RepositoryDocuments.Exists(FolderOf(document), target, NamesIn))
                .Select(target => $"{document} -> {target}"))
            .ToList();

        Assert.IsEmpty(broken, "Links to a file that is not there:\n" + string.Join('\n', broken));

        string[] NamesIn(string folder)
        {
            if (!listings.TryGetValue(folder, out var names))
            {
                var path = Path.Combine(Root, folder);
                names = Directory.Exists(path)
                    ? Directory.EnumerateFileSystemEntries(path).Select(entry => Path.GetFileName(entry)).ToArray()
                    : [];
                listings.Add(folder, names);
            }

            return names;
        }
    }

    [TestMethod]
    public void DecisionIndex_EveryDecisionRecord_IsLinked()
    {
        var records = Documents(Decisions + "/ADR-").Select(path => path[(Decisions.Length + 1)..]);
        var missing = RepositoryDocuments.UnindexedDecisions(Read(Decisions + "/README.md"), records);

        Assert.IsEmpty(missing, $"Records {Decisions}/README.md does not link: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void ConformanceAndProductDocuments_EachTestNamed_IsDeclared()
    {
        var tests = new DocumentedTestNames(Files, Read);
        var missing = Documents("Documentation/Conformance/").Concat(Documents("Documentation/Product/"))
            .SelectMany(document => tests.Missing(Read(document)).Select(name => $"{document} {name}"))
            .ToList();

        Assert.IsEmpty(missing, "Tests named that no test project declares:\n" + string.Join('\n', missing));
    }

    [TestMethod]
    public void Files_TheRepository_HoldsDocumentsAndNoneOfTheFoldersLeftOut()
    {
        Assert.Contains("Documentation/Product/Requirements.md", Files);
        Assert.DoesNotContain(
            path => path.StartsWith("Tasks/", StringComparison.Ordinal)
                || path.StartsWith(".claude/worktrees/", StringComparison.Ordinal)
                || path.Contains("/bin/", StringComparison.Ordinal)
                || path.Contains("/UpstreamTestCases/data/", StringComparison.Ordinal),
            Files);
    }

    [TestMethod]
    public void RelativeLinkTargets_EveryKindOfLink_ReturnsOnlyThoseThatNameAFile()
    {
        var targets = RepositoryDocuments.RelativeLinkTargets(
            """
            [one](a.md) [two](../b.md#part "title") <img src="c.gif">
            [web](https://example.org/x.md) [here](#part) `[span](no.md)`
            ```
            [block](no.md)
            ```
            [ref]: <d%20e.md>
            """);

        CollectionAssert.AreEqual(new[] { "a.md", "../b.md", "c.gif", "d e.md" }, targets.ToArray());
    }

    [TestMethod]
    [DataRow("Docs", "Page.md", true)]
    [DataRow("Docs", "./Page.md", true)]
    [DataRow("Docs", "../README.md", true)]
    [DataRow("Docs", "/README.md", true)]
    [DataRow("Docs", "../../actions", true)]
    [DataRow("Docs", "page.md", false)]
    [DataRow("Docs", "Missing.md", false)]
    [DataRow("", "docs/Page.md", false)]
    public void Exists_TargetInAMadeUpTree_SaysWhetherItIsThere(string folder, string target, bool expected)
    {
        Assert.AreEqual(expected, RepositoryDocuments.Exists(folder, target, NamesIn));

        static IEnumerable<string> NamesIn(string listed) => listed switch
        {
            "" => ["Docs", "README.md"],
            "Docs" => ["Page.md"],
            _ => [],
        };
    }

    [TestMethod]
    public void UnindexedDecisions_IndexLackingARecord_ReturnsIt()
    {
        var missing = RepositoryDocuments.UnindexedDecisions(
            "[ADR-0001](ADR-0001-a.md) ADR-0002-b.md", ["ADR-0001-a.md", "ADR-0002-b.md"]);

        CollectionAssert.AreEqual(new[] { "ADR-0002-b.md" }, missing.ToArray());
    }

    [TestMethod]
    [DataRow("`SampleTests` and SampleTests.Get_Found_Answers.")]
    [DataRow("`SampleTests.Put_Full_Refuses`, a member of its base")]
    [DataRow("`SampleTests.Part.cs` and `Area/Surl.Sample.UnitTests/SampleTests.cs`")]
    [DataRow("`Surl.Sample.UnitTests`, `Surl.<Name>.UnitTests`, `.UnitTests`, Tests.")]
    [DataRow("`Surl.Sample.SampleTests.Get_Found_Answers`")]
    [DataRow("`Sample*Tests`, `Sam…Tests`, `<Family>Tests`, `…pleTests`, `SampleTests.Get_*`")]
    [DataRow("`SampleTests.Get_Found_Answers`, `..._Found_Answers`")]
    [DataRow("`Get_Found_Answers`")]
    public void Missing_DeclaredName_ReturnsNothing(string line)
    {
        Assert.IsEmpty(Sample().Missing(line));
    }

    [TestMethod]
    [DataRow("`OtherTests`", "OtherTests")]
    [DataRow("SampleTests.Get_Lost_Answers", "SampleTests.Get_Lost_Answers")]
    [DataRow("`SampleTests.Part`", "SampleTests.Part")]
    [DataRow("`SampleTests.Names`", "SampleTests.Names")]
    [DataRow("`SampleTests.Helper`", "SampleTests.Helper")]
    [DataRow("`TLS_PSK_WITH_AES_128` `SampleTests.Lost`", "SampleTests.Lost")]
    [DataRow("`SampleTests.Other.cs`", "SampleTests.Other.cs")]
    [DataRow("`Surl.Other.UnitTests`", "Surl.Other.UnitTests")]
    [DataRow("`Other*Tests`", "Other*Tests")]
    [DataRow("`SampleTests.Put_` alone", "SampleTests.Put_")]
    [DataRow("`…OtherTests`", "…OtherTests")]
    [DataRow("`SampleTests`, `..._Lost_Answers`", "…_Lost_Answers")]
    [DataRow("`Get_Lost_Answers`", "Get_Lost_Answers")]
    public void Missing_PlantedName_ReturnsItWithItsLine(string line, string name)
    {
        CollectionAssert.AreEqual(new[] { "line 2: " + name }, Sample().Missing("first\n" + line).ToArray());
    }

    private static DocumentedTestNames Sample() =>
        new(
            ["Area/Surl.Sample.UnitTests/SampleTests.cs", "Area/Surl.Sample.UnitTests/SampleTests.Part.cs"],
            path => path.EndsWith("Part.cs", StringComparison.Ordinal)
                ? "public sealed partial class SampleTests\n{\n    private static readonly string[] Names = [];\n}\n"
                : """
                public partial class SampleTests : SampleTestBase
                {
                    public async Task Get_Found_Answers() { }
                    private static int Helper() => 0;
                }
                public abstract class SampleTestBase
                {
                    public void Put_Full_Refuses()
                }
                """);

    private static IEnumerable<string> Documents(string prefix) =>
        Files.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)
            && path.EndsWith(".md", StringComparison.Ordinal));

    private static string FolderOf(string document) =>
        document.Contains('/', StringComparison.Ordinal) ? document[..document.LastIndexOf('/')] : string.Empty;

    private static string Read(string path) => File.ReadAllText(Path.Combine(Root, path));
}
