using System.Globalization;
using System.Text.RegularExpressions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Recognises the <c>&lt;precheck&gt;</c> and <c>&lt;postcheck&gt;</c> lines ADR-0080's amendment of
/// BL-2340 lists as forms 7 to 9 - the <c>test610.pl</c> and <c>test613.pl</c> lines - and gives the
/// actions each stands for. A part is recognised only when it holds exactly one line and the whole
/// line matches a form, every path staying inside the case's log directory.
/// </summary>
/// <remarks>
/// The part is the one the selector parses: <c>%PERL</c>, <c>%SRCDIR</c>, <c>%PWD</c>,
/// <c>%LOGDIR</c> and <c>%TESTNUMBER</c> are not given and so still written.
/// </remarks>
public static class UpstreamTestCaseCheckLines
{
    private const string PathPattern =
        @"(?:%PWD/)?%LOGDIR(?:/(?!\.\.?(?:[/ ""]|$))(?:%TESTNUMBER|[A-Za-z0-9._-])+)+";

    private const string Script = @"^%PERL %SRCDIR/libtest/(?<script>test610|test613|test%TESTNUMBER)\.pl";

    private static readonly Regex FileActions = Anchored(
        Script + $@"(?: (?<action>(?:mkdir|rmdir|rm|gone) {PathPattern}|move {PathPattern} {PathPattern}))+\z");

    private static readonly Regex Prepare = Anchored(Script + $@" prepare (?<directory>{PathPattern})\z");

    private static readonly Regex Postprocess = Anchored(
        Script + $@" postprocess (?<directory>{PathPattern})(?: (?<file>{PathPattern})(?: (?<seconds>-?[0-9]{{1,18}}))?)?\z");

    /// <summary>
    /// Recognises a <c>&lt;client&gt;&lt;precheck&gt;</c>.
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="part">The part.</param>
    /// <returns>The actions, in order, or <see langword="null"/> when the part is not recognised.</returns>
    public static IReadOnlyList<UpstreamTestCaseCheckAction>? RecognisePrecheck(int number, UpstreamTestCasePart part) =>
        SingleLine(part) is { } line ? RecogniseFileActions(number, line) ?? RecognisePrepare(number, line) ?? UpstreamTestCasePerlCheckLines.RecognisePrecheck(line) : null;

    /// <summary>
    /// Recognises a <c>&lt;verify&gt;&lt;postcheck&gt;</c>.
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="part">The part.</param>
    /// <returns>The actions, in order, or <see langword="null"/> when the part is not recognised.</returns>
    public static IReadOnlyList<UpstreamTestCaseCheckAction>? RecognisePostcheck(int number, UpstreamTestCasePart part) =>
        SingleLine(part) is { } line ? RecogniseFileActions(number, line) ?? RecognisePostprocess(number, line) ?? UpstreamTestCasePerlCheckLines.RecognisePostcheck(line) : null;

    private static Regex Anchored(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    private static string? SingleLine(UpstreamTestCasePart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        return part.Lines.Count == 1 ? part.Lines[0].TrimEnd('\n') : null;
    }

    // The line matched against a form whose script is test<script>.pl, which only the case of
    // that number may also write as test%TESTNUMBER.pl.
    private static Match? MatchScript(Regex form, int number, string line, int script)
    {
        var match = form.Match(line);
        var name = match.Groups["script"].Value;
        var named = name == string.Create(CultureInfo.InvariantCulture, $"test{script}")
            || (name == "test%TESTNUMBER" && number == script);

        return named ? match : null;
    }

    private static UpstreamTestCaseCheckAction[]? RecogniseFileActions(int number, string line) =>
        MatchScript(FileActions, number, line, 610) is { } match
            ? [.. match.Groups["action"].Captures.Select(capture => FileAction(capture.Value.Split(' ')))]
            : null;

    private static UpstreamTestCaseCheckAction FileAction(string[] words) =>
        words[0] switch
        {
            "mkdir" => new UpstreamTestCaseMakeDirectoryAction(words[1]),
            "rmdir" => new UpstreamTestCaseRemoveDirectoryAction(words[1]),
            "rm" => new UpstreamTestCaseRemoveFileAction(words[1]),
            "gone" => new UpstreamTestCaseRequireGoneAction(words[1]),
            _ => new UpstreamTestCaseMoveFileAction(words[1], words[2]),
        };

    private static UpstreamTestCaseCheckAction[]? RecognisePrepare(int number, string line) =>
        MatchScript(Prepare, number, line, 613) is { } match
            ? [new UpstreamTestCasePrepareListingDirectoryAction(match.Groups["directory"].Value)]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecognisePostprocess(int number, string line) =>
        MatchScript(Postprocess, number, line, 613) is { } match ? [PostprocessAction(match.Groups)] : null;

    private static UpstreamTestCasePostprocessListingDirectoryAction PostprocessAction(GroupCollection groups)
    {
        var file = groups["file"];
        var seconds = groups["seconds"];

        return new UpstreamTestCasePostprocessListingDirectoryAction(
            groups["directory"].Value,
            file.Success ? file.Value : null,
            seconds.Success ? long.Parse(seconds.Value, CultureInfo.InvariantCulture) : null);
    }
}
