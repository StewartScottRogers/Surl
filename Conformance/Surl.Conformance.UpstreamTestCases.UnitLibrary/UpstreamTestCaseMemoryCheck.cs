using System.Globalization;
using System.Text.RegularExpressions;
using Lines = Surl.Conformance.UpstreamTestCases.UpstreamTestCaseVerifyLines;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The memory check runtests makes of a case played with a <c>TrackMemory</c> build
/// (<c>singletest_check</c> in <c>tests/runtests.pl</c> at tag <c>curl-8_21_0</c>): nothing left
/// behind, and no more allocations, nor bytes at once, than the case's
/// <c>&lt;verify&gt;&lt;limits&gt;</c> allows, else 1000 allocations and 1000000 bytes.
/// </summary>
internal static class UpstreamTestCaseMemoryCheck
{
    private const long DefaultAllocationLimit = 1000;

    private const long DefaultByteLimit = 1000000;

    /// <summary>
    /// Checks a run's memory dump.
    /// </summary>
    /// <param name="verify">The case's verify section, or <see langword="null"/>.</param>
    /// <param name="dump">The dump curl wrote.</param>
    /// <returns><see langword="null"/> when runtests would accept it, else the failure as <c>memory</c>, <c>allocs</c> or <c>allocsize</c>.</returns>
    public static UpstreamTestCaseVerifyResult? Check(UpstreamTestCaseSection? verify, byte[] dump)
    {
        var analysis = UpstreamTestCaseMemoryAnalysis.Analyze(dump);
        if (analysis.Problems.Count > 0)
        {
            return UpstreamTestCaseVerifyResult.Fail("memory", string.Join("; ", analysis.Problems));
        }

        var limits = Lines.Of(verify, "limits");
        var allocationLimit = Limit(limits, AllocationsLine, DefaultAllocationLimit);
        if (analysis.Allocations > allocationLimit)
        {
            return UpstreamTestCaseVerifyResult.Fail("allocs", $"{allocationLimit} allocations allowed, did {analysis.Allocations}");
        }

        var byteLimit = Limit(limits, MaximumLine, DefaultByteLimit);
        return analysis.MaximumAllocated > byteLimit
            ? UpstreamTestCaseVerifyResult.Fail("allocsize", $"{byteLimit} bytes allowed at once, had {analysis.MaximumAllocated}")
            : null;
    }

    // As runtests, the last line naming the figure wins.
    private static long Limit(IEnumerable<string> lines, Regex name, long otherwise) =>
        lines.Select(line => name.Match(line))
            .Where(match => match.Success)
            .Select(match => long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .LastOrDefault(otherwise);

    private static readonly Regex AllocationsLine = new("^Allocations: ([0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MaximumLine = new("^Maximum allocated: ([0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
