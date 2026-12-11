using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Rewrites an SFTP directory listing curl saved into the canonical form <c>test613.pl</c> gives
/// it at tag <c>curl-8_21_0</c>: what differs between machines (permissions beyond the owner's
/// read and write, owner, group, a directory's size and date) is masked, the <c>.</c> and
/// <c>..</c> directories are dropped and the lines are sorted by name.
/// </summary>
public static class UpstreamTestCaseSftpListing
{
    // The column the name starts at in a canonical line, by which the lines are sorted.
    private const int NameColumn = 57;

    // ECMAScript keeps \s and \S to ASCII, as Perl reads these bytes.
    private static readonly Regex LongName = new(
        @"^(.)(..).(..).(..).\s*(\S+)\s+\S+\s+\S+\s+(\S+)\s+(\S+\s+\S+\s+\S+)\s+(.*)$",
        RegexOptions.ECMAScript | RegexOptions.CultureInvariant);

    /// <summary>
    /// Rewrites <paramref name="listing"/>.
    /// </summary>
    /// <param name="listing">The listing's bytes, read as Latin-1 lines.</param>
    /// <returns>The canonical listing.</returns>
    public static byte[] Canonicalise(byte[] listing)
    {
        ArgumentNullException.ThrowIfNull(listing);

        var lines = Regex.Split(Encoding.Latin1.GetString(listing), "(?<=\n)", RegexOptions.CultureInvariant)
            .Where(line => line.Length > 0)
            .Select(CanonicaliseLine)
            .OfType<string>()
            .OrderBy(SortKey, StringComparer.Ordinal);

        return Encoding.Latin1.GetBytes(string.Concat(lines));
    }

    private static string SortKey(string line)
    {
        var text = line.TrimEnd('\n');

        return text.Length > NameColumn ? text[NameColumn..] : string.Empty;
    }

    // Null drops the line. A line that does not match has an empty first group and is kept.
    private static string? CanonicaliseLine(string line)
    {
        var match = LongName.Match(line.TrimEnd('\n'));

        return match.Groups[1].Value switch
        {
            "d" => CanonicaliseDirectory(match.Groups[8].Value),
            "-" => CanonicaliseFile(match.Groups),
            _ => line,
        };
    }

    private static string? CanonicaliseDirectory(string name) =>
        name is "." or ".." ? null : $"d?????????    N U         U               N ???  N NN:NN {name}\n";

    private static string CanonicaliseFile(GroupCollection groups) => string.Create(
        CultureInfo.InvariantCulture,
        $"-{groups[2].Value}???????{groups[5].Value,5} U         U {groups[6].Value,15} {groups[7].Value} {groups[8].Value}\n");
}
