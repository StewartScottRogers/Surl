using System.Text.RegularExpressions;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The checks <see cref="RepositoryDocumentsTests"/> makes on the repository's Markdown documents:
/// which relative links a document holds and which of them lead nowhere, which decision records an
/// index leaves out, and which test names a document gives that no test project declares. Each is
/// a function of text, so a planted fault is proven on made-up text.
/// </summary>
internal static partial class RepositoryDocuments
{
    /// <summary>The folder of upstream curl's test data, which is input and not a document of Surl's.</summary>
    private const string UpstreamTestData = "Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data";

    /// <summary>
    /// Returns every file below the root, relative to it and with forward slashes, leaving out build
    /// output, <c>.vs</c>, the task board, the root <c>data</c> folder, the upstream test data and
    /// every nested checkout, which includes <c>.claude/worktrees</c>.
    /// </summary>
    internal static IReadOnlyList<string> Files(string root)
    {
        var files = new List<string>();
        var folders = new Stack<string>([root]);

        while (folders.TryPop(out var folder))
        {
            files.AddRange(Directory.EnumerateFiles(folder).Select(file => Relative(root, file)));

            foreach (var child in Directory.EnumerateDirectories(folder))
            {
                if (IsScanned(root, child))
                {
                    folders.Push(child);
                }
            }
        }

        return files;
    }

    /// <summary>
    /// Returns the relative link targets of a Markdown document, without their fragments. Links
    /// inside code blocks and code spans are examples, not links, and a target with a scheme or only
    /// a fragment does not name a file.
    /// </summary>
    internal static IReadOnlyList<string> RelativeLinkTargets(string markdown)
    {
        var prose = CodeSpan().Replace(CodeBlock().Replace(markdown, string.Empty), "code");

        return Link().Matches(prose)
            .Select(match => match.Groups["target"].Value.Split('#')[0])
            .Where(target => target.Length > 0 && !Scheme().IsMatch(target))
            .Select(Uri.UnescapeDataString)
            .ToList();
    }

    /// <summary>
    /// Says whether a link target, read from a document in the given folder, names a file or folder
    /// that exists with exactly that case. A target that climbs above the root names a page of the
    /// repository's web site, not a file, and is let through.
    /// </summary>
    internal static bool Exists(string documentFolder, string target, Func<string, IEnumerable<string>> namesIn)
    {
        var segments = target.StartsWith('/') ? [] : documentFolder.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();

        foreach (var segment in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return true;
                }

                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".")
            {
                if (!namesIn(string.Join('/', segments)).Contains(segment, StringComparer.Ordinal))
                {
                    return false;
                }

                segments.Add(segment);
            }
        }

        return true;
    }

    /// <summary>Returns the decision record file names that the index links nowhere to.</summary>
    internal static IReadOnlyList<string> UnindexedDecisions(string index, IEnumerable<string> decisionFileNames)
    {
        var linked = RelativeLinkTargets(index).ToHashSet(StringComparer.Ordinal);

        return decisionFileNames.Where(name => !linked.Contains(name)).Order(StringComparer.Ordinal).ToList();
    }

    private static bool IsScanned(string root, string folder)
    {
        var name = Path.GetFileName(folder);
        var relative = Relative(root, folder);

        return name is not ("bin" or "obj" or ".git" or ".vs")
            && relative is not ("data" or "Tasks" or UpstreamTestData)
            && !Path.Exists(Path.Combine(folder, ".git"));
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    [GeneratedRegex(@"^[ \t]*(```|~~~)[\s\S]*?^[ \t]*\1[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"(`+)(?:(?!\1)[^\r\n]|\r?\n(?![ \t]*\r?\n))+?\1")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(
        @"(?:\]\(\s*<?|^[ \t]*\[[^\]^\r\n]+\]:[ \t]*<?|\b(?:href|src|srcset)="")(?<target>[^)\s>""]+)",
        RegexOptions.Multiline)]
    private static partial Regex Link();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]+:")]
    private static partial Regex Scheme();
}
