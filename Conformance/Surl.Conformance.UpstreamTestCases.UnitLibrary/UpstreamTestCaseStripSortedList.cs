using System.Text.RegularExpressions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The strip line that rewrites a header holding a list, so that the order its items were sent in
/// does not count (ADR-0080 decision 4, amended 2026-12-31; test 1286):
/// <c>if(s/P//) { $_ = $1 . join('J', map { s///; ...; $_ } sort split(/S/, $2)) . $3; }</c>.
/// A line <c>P</c> matches becomes group 1, then group 2 split at <c>S</c>, sorted by character
/// code, each item rewritten by the <c>s///</c> operations and joined with <c>J</c>, then group 3.
/// </summary>
internal static class UpstreamTestCaseStripSortedList
{
    private static readonly Regex Line = new(
        @"^\s*if\s*\(\s*s/(?<line>(?:\\.|[^/\\])*)//\s*\)\s*\{\s*\$_\s*=\s*\$1\s*\.\s*join\(\s*'(?<joiner>[^'\\]*)'\s*,\s*"
        + @"map\s*\{(?<edits>.*?)\$_\s*\}\s*sort\s+split\(\s*/(?<separator>(?:\\.|[^/\\])*)/\s*,\s*\$2\s*\)\s*\)\s*\.\s*\$3\s*;?\s*\}\s*;?\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex Edit = new(
        @"\G\s*(?<substitution>s/(?:\\.|[^/\\])*/(?:\\.|[^/\\])*/[A-Za-z]*)\s*;",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>
    /// Reads the line into an operation on one line of output.
    /// </summary>
    /// <param name="text">The strip line.</param>
    /// <returns>The operation, or <see langword="null"/> when the line is not of this form or a part of it is unsupported.</returns>
    public static Func<string, string>? TryParse(string text)
    {
        var line = Line.Match(text);

        if (!line.Success)
        {
            return null;
        }

        var pattern = UpstreamTestCasePerlRegex.TryCreate(line.Groups["line"].Value, ignoreCase: false);
        var separator = UpstreamTestCasePerlRegex.TryCreate(line.Groups["separator"].Value, ignoreCase: false);
        var edits = ParseEdits(line.Groups["edits"].Value);

        return pattern is null || separator is null || edits is null
            ? null
            : Operation(pattern, separator, line.Groups["joiner"].Value, edits);
    }

    private static Func<string, string> Operation(Regex pattern, Regex separator, string joiner, List<UpstreamTestCaseStripLine> edits) =>
        text =>
        {
            var match = pattern.Match(text);

            if (!match.Success)
            {
                return text;
            }

            var items = SplitAsPerl(separator, match.Groups[2].Value)
                .Order(StringComparer.Ordinal)
                .Select(item => edits.Aggregate(item, (current, edit) => edit.Apply(current)));

            return match.Groups[1].Value + string.Join(joiner, items) + match.Groups[3].Value;
        };

    // Perl's split drops the empty fields at the end; .NET's keeps them.
    private static IEnumerable<string> SplitAsPerl(Regex separator, string text)
    {
        var items = separator.Split(text);
        var count = items.Length;

        while (count > 0 && items[count - 1].Length == 0)
        {
            count--;
        }

        return items.Take(count);
    }

    private static List<UpstreamTestCaseStripLine>? ParseEdits(string text)
    {
        var edits = new List<UpstreamTestCaseStripLine>();
        var index = 0;

        while (!string.IsNullOrWhiteSpace(text[index..]))
        {
            var match = Edit.Match(text, index);
            var edit = match.Success ? UpstreamTestCaseStripLine.TryParse(match.Groups["substitution"].Value) : null;

            if (edit is null)
            {
                return null;
            }

            edits.Add(edit);
            index += match.Length;
        }

        return edits;
    }
}
