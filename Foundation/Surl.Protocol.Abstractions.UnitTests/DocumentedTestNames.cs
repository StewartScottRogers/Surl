using System.Text.RegularExpressions;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The test names a document may give, and whether the test projects declare them. The forms are:
/// <list type="bullet">
/// <item><c>SomethingTests</c>: a class.</item>
/// <item><c>SomethingTests.Member</c>: a test or set-up method of that class or of a class it derives from, or
/// any member of it whose name holds an underscore. A helper, field or property is not a test.</item>
/// <item><c>SomethingTests.Part.cs</c>, or a path ending so: a file.</item>
/// <item><c>Surl.Area.UnitTests</c>: a test project.</item>
/// <item><c>*</c>, <c>…</c> or <c>&lt;Word&gt;</c> inside a name: any text, and at least one match.</item>
/// <item><c>…Ending</c> or <c>..._Ending</c>: the end of a class or member name given in full
/// elsewhere, of a class named on the same line when the line names one.</item>
/// <item>A code span of three or more words joined by underscores, each starting with a capital or digit, with a lower-case letter somewhere: a member of some test class.</item>
/// </list>
/// </summary>
internal sealed partial class DocumentedTestNames
{
    private readonly Dictionary<string, TestClassDeclaration> classes = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> files;
    private HashSet<string>? allMembers;

    /// <summary>Reads the test classes from the source of every file in a test project.</summary>
    /// <param name="files">Every file of the repository, relative, with forward slashes.</param>
    /// <param name="readSource">Returns the text of one of those files.</param>
    internal DocumentedTestNames(IReadOnlyList<string> files, Func<string, string> readSource)
    {
        this.files = files;

        foreach (var file in files.Where(path => path.EndsWith(".cs", StringComparison.Ordinal)
            && path.Contains(".UnitTests/", StringComparison.Ordinal)))
        {
            ReadDeclarations(readSource(file));
        }
    }

    /// <summary>Returns each test name in the document that nothing declares, with its line number.</summary>
    internal IReadOnlyList<string> Missing(string markdown) =>
        markdown.Split('\n')
            .SelectMany((line, index) => MissingOnLine(line).Select(name => $"line {index + 1}: {name}"))
            .ToList();

    private IEnumerable<string> MissingOnLine(string line)
    {
        var words = Word().Matches(line.Replace("...", "…", StringComparison.Ordinal).Replace("**", " ", StringComparison.Ordinal))
            .Select(match => match.Value.TrimEnd('.', '-', '/'))
            .ToList();
        var classesOnLine = words.SelectMany(word => word.Split('.'))
            .Where(classes.ContainsKey)
            .ToList();
        var bareMembers = BareMember().Matches(line).Select(match => match.Groups["name"].Value);

        return words.Where(word => !IsDeclared(word, classesOnLine))
            .Concat(bareMembers.Where(member => !AllMembers.Contains(member)));
    }

    private bool IsDeclared(string word, IReadOnlyList<string> classesOnLine)
    {
        if (word.StartsWith('…'))
        {
            return IsDeclaredEnding(word.TrimStart('…', '.'), classesOnLine);
        }

        if (!word.Contains("Tests", StringComparison.Ordinal))
        {
            return true;
        }

        return word.Contains('/', StringComparison.Ordinal) || word.EndsWith(".cs", StringComparison.Ordinal)
            ? IsDeclaredPath(word)
            : IsDeclaredDottedName(word.Split('.'));
    }

    private bool IsDeclaredPath(string word)
    {
        var path = word.TrimStart('.', '/');
        var pattern = new Regex("(^|/)" + Pattern(path) + "(/|$)");

        return files.Any(pattern.IsMatch);
    }

    private bool IsDeclaredDottedName(string[] segments)
    {
        var at = Array.FindLastIndex(segments, segment => segment.EndsWith("Tests", StringComparison.Ordinal));

        if (at < 0 || segments[at] is "Tests")
        {
            return true;
        }

        if (segments[at] == "UnitTests")
        {
            return IsDeclaredProject(string.Join('.', segments[..(at + 1)]));
        }

        var matching = ClassesMatching(segments[at]);

        return at == segments.Length - 1 ? matching.Count > 0 : HasMember(matching, segments[at + 1]);
    }

    private bool IsDeclaredProject(string name) =>
        name is "UnitTests" or ".UnitTests" || IsDeclaredPath(name);

    private bool IsDeclaredEnding(string ending, IReadOnlyList<string> classesOnLine)
    {
        if (ending.EndsWith("Tests", StringComparison.Ordinal))
        {
            return classes.Keys.Any(name => name.EndsWith(ending, StringComparison.Ordinal));
        }

        if (!ending.Contains('_', StringComparison.Ordinal))
        {
            return true;
        }

        var members = classesOnLine.Count > 0 ? classesOnLine.SelectMany(Members) : AllMembers;

        return members.Any(member => member.EndsWith(ending, StringComparison.Ordinal));
    }

    private List<string> ClassesMatching(string name)
    {
        if (!Placeholder().IsMatch(name))
        {
            return classes.ContainsKey(name) ? [name] : [];
        }

        var pattern = WholeName(name);

        return classes.Keys.Where(className => pattern.IsMatch(className)).ToList();
    }

    private bool HasMember(IEnumerable<string> classNames, string name)
    {
        var members = classNames.SelectMany(Members);

        return Placeholder().IsMatch(name)
            ? members.Any(WholeName(name).IsMatch)
            : members.Contains(name, StringComparer.Ordinal);
    }

    private HashSet<string> AllMembers =>
        allMembers ??= classes.Keys.SelectMany(Members).ToHashSet(StringComparer.Ordinal);

    private IEnumerable<string> Members(string className) =>
        classes.TryGetValue(className, out var declaration)
            ? declaration.Members.Concat(declaration.Bases.SelectMany(Members))
            : [];

    private void ReadDeclarations(string source)
    {
        TestClassDeclaration? current = null;
        var attributed = false;

        foreach (var line in source.Split('\n'))
        {
            var type = TypeDeclarationLine().Match(line);

            if (type.Success)
            {
                current = Declaration(type.Groups["name"].Value);

                if (type.Groups["base"].Success)
                {
                    current.Bases.Add(type.Groups["base"].Value);
                }
            }
            else if (MemberDeclarationLine().Match(line) is { Success: true } member)
            {
                AddTest(current, member.Groups["name"].Value, attributed);
                attributed = false;
            }
            else
            {
                attributed |= TestAttributeLine().IsMatch(line);
            }
        }
    }

    /// <summary>
    /// Keeps a member a document may name as a test: one a test attribute marks, or one named in the
    /// <c>Method_Condition_Result</c> form. A helper is not a test.
    /// </summary>
    private static void AddTest(TestClassDeclaration? type, string member, bool attributed)
    {
        if (attributed || member.Contains('_', StringComparison.Ordinal))
        {
            type?.Members.Add(member);
        }
    }

    private TestClassDeclaration Declaration(string name)
    {
        if (!classes.TryGetValue(name, out var declaration))
        {
            declaration = new TestClassDeclaration([], []);
            classes.Add(name, declaration);
        }

        return declaration;
    }

    private static Regex WholeName(string name) => new("^" + Pattern(name) + "$");

    /// <summary>The text of a name as a regular expression, its placeholders matching any text.</summary>
    private static string Pattern(string name) =>
        string.Join(".*", Placeholder().Split(name).Select(Regex.Escape));

    [GeneratedRegex(@"(?:[A-Za-z0-9_.*…/-]|<[A-Za-z]+>)+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\*|…|<[A-Za-z]+>")]
    private static partial Regex Placeholder();

    [GeneratedRegex("`(?<name>(?=[A-Za-z0-9_]*[a-z])[A-Z][A-Za-z0-9]*(?:_[A-Z0-9][A-Za-z0-9]*){2,})`")]
    private static partial Regex BareMember();

    [GeneratedRegex(@"^(?:[a-z]+ )*(?:class|record|struct) (?<name>\w+)(?:<[^>]*>)?(?:\([^)]*\))?(?:\s*:\s*(?<base>\w+))?")]
    private static partial Regex TypeDeclarationLine();

    [GeneratedRegex(@"^    (?:public|internal|private|protected)\b[^=]*?\b(?<name>\w+)(?:<[^<>()]*>)?(?:\(|\s*(?:=|;|\{|\r?$))")]
    private static partial Regex MemberDeclarationLine();

    [GeneratedRegex(@"^    \[(?:TestMethod|DataTestMethod|DataRow|DynamicData|TestInitialize|ClassInitialize|AssemblyInitialize)\b")]
    private static partial Regex TestAttributeLine();

    private sealed record TestClassDeclaration(HashSet<string> Members, List<string> Bases);
}
