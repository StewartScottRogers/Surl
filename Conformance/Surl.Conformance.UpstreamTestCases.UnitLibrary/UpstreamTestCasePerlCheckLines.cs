using System.Globalization;
using System.Text.RegularExpressions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Recognises the Perl one-liner and <c>%RESOLVE</c> lines ADR-0080's amendment of BL-2340 lists as
/// forms 1 to 6 - the address, resolver, file-time and numbered-file checks of cases 8, 241, 762,
/// 1082, 1083, 1443, 1444 and 1683 - and gives the action each stands for. No Perl runs.
/// </summary>
/// <remarks>
/// A line is recognised only when the whole of it matches a form; the caller has already required
/// the part to be one line.
/// </remarks>
internal static class UpstreamTestCasePerlCheckLines
{
    // PATH of the amendment: a path inside the case's log directory, no . or .. segment.
    private const string PathPattern =
        @"(?:%PWD/)?%LOGDIR(?:/(?!\.\.?(?:[/ ""]|$))(?:%TESTNUMBER|[A-Za-z0-9._-])+)+";

    private const string Message = @"[^'""\\$@]*";

    private const string FileText = @"[^""'\\$@%]*";

    private static readonly Regex LoopbackHostAddress = Anchored(
        @"%PERL -e 'if\(""%HOSTIP"" !~ /\\\.0\\\.0\\\.1\$/\) \{print ""(?<message>" + Message + @")""; exit\(1\)\}'");

    private static readonly Regex ClientAddress = Anchored(
        @"%PERL -e ""print '(?<message>" + Message + @")' if\('%CLIENTIP' ne '(?<address>[0-9.]+)'\);""");

    private static readonly Regex Resolve = Anchored(@"%RESOLVE --ipv6 ip6-localhost");

    private static readonly Regex ClientAddressThenResolve = Anchored(
        @"%PERL -e ""if\('%CLIENT6IP' ne '(?<address>\[[0-9a-f:]+\])'\) \{print '(?<message>" + Message
        + @")';\} else \{exec '%RESOLVE --ipv6 ip6-localhost'; print 'Cannot run precheck resolve';\}""");

    private static readonly Regex FileTime = Anchored(
        @"%PERL -e 'exit\(\(stat\(""(?<path>" + PathPattern + @")""\)\)\[9\] != (?<seconds>-?[0-9]{1,18})\)'");

    private static readonly Regex WriteNumberedFiles = Anchored(
        NumberedFilesLoop(">", @"print FH ""(?<text>" + FileText + @")"" ;"));

    private static readonly Regex RequireNumberedFiles = Anchored(
        NumberedFilesLoop("<", @"\(<FH> eq ""(?<text>" + FileText + @")"" and <FH> eq """"\) or die ""incorrect \$filename"" ;"));

    internal static IReadOnlyList<UpstreamTestCaseCheckAction>? RecognisePrecheck(string line) =>
        RecogniseLoopbackHostAddress(line)
        ?? RecogniseClientAddress(line)
        ?? RecogniseResolve(line)
        ?? RecogniseClientAddressThenResolve(line)
        ?? RecogniseWriteNumberedFiles(line);

    internal static IReadOnlyList<UpstreamTestCaseCheckAction>? RecognisePostcheck(string line) =>
        RecogniseFileTime(line) ?? RecogniseRequireNumberedFiles(line);

    private static Regex Anchored(string pattern) => new("^" + pattern + @"\z", RegexOptions.CultureInvariant);

    private static string NumberedFilesLoop(string mode, string body) =>
        @"%PERL -e 'for my \$i \(\(1\.\.100\)\) \{ my \$filename = ""(?<prefix>" + PathPattern
        + @")\.\$i""; open\(FH, """ + mode + @""", \$filename\) or die \$!; " + body + @" close\(FH\) \}'";

    private static UpstreamTestCaseCheckAction[]? RecogniseLoopbackHostAddress(string line) =>
        LoopbackHostAddress.Match(line) is { Success: true } match
            ? [new UpstreamTestCaseRequireLoopbackHostAddressAction(match.Groups["message"].Value)]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseClientAddress(string line) =>
        ClientAddress.Match(line) is { Success: true } match
            ? [new UpstreamTestCaseRequireClientAddressAction("CLIENTIP", match.Groups["address"].Value, match.Groups["message"].Value)]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseResolve(string line) =>
        Resolve.IsMatch(line) ? [new UpstreamTestCaseResolveIPv6HostAction("ip6-localhost")] : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseClientAddressThenResolve(string line) =>
        ClientAddressThenResolve.Match(line) is { Success: true } match
            ?
            [
                new UpstreamTestCaseRequireClientAddressAction("CLIENT6IP", match.Groups["address"].Value, match.Groups["message"].Value),
                new UpstreamTestCaseResolveIPv6HostAction("ip6-localhost"),
            ]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseFileTime(string line) =>
        FileTime.Match(line) is { Success: true } match
            ?
            [
                new UpstreamTestCaseRequireFileTimeAction(
                    match.Groups["path"].Value,
                    long.Parse(match.Groups["seconds"].Value, CultureInfo.InvariantCulture)),
            ]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseWriteNumberedFiles(string line) =>
        WriteNumberedFiles.Match(line) is { Success: true } match
            ? [new UpstreamTestCaseWriteNumberedFilesAction(match.Groups["prefix"].Value, match.Groups["text"].Value)]
            : null;

    private static UpstreamTestCaseCheckAction[]? RecogniseRequireNumberedFiles(string line) =>
        RequireNumberedFiles.Match(line) is { Success: true } match
            ? [new UpstreamTestCaseRequireNumberedFilesAction(match.Groups["prefix"].Value, match.Groups["text"].Value)]
            : null;
}
