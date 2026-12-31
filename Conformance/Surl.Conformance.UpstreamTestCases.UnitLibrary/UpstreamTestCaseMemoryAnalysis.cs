using System.Text;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// What a memory dump curl wrote under <c>CURL_MEMDEBUG</c> says about its run, as upstream's
/// <c>memanalyze</c> (<c>tests/memanalyzer.pm</c> at tag <c>curl-8_21_0</c>) reads it: what
/// runtests faults (leaked memory, sockets, files and address lists, and unmatched or unreadable
/// lines), and the two figures a case's <c>&lt;limits&gt;</c> bound.
/// </summary>
/// <param name="Problems">What runtests faults, one line each; empty when the run left nothing behind.</param>
/// <param name="Allocations">How many <c>malloc</c>, <c>calloc</c>, <c>realloc</c>, <c>strdup</c> and <c>wcsdup</c> calls the run made.</param>
/// <param name="MaximumAllocated">The most bytes allocated at one time.</param>
public sealed record UpstreamTestCaseMemoryAnalysis(IReadOnlyList<string> Problems, long Allocations, long MaximumAllocated)
{
    /// <summary>
    /// Reads a memory dump.
    /// </summary>
    /// <param name="dump">The dump's bytes, lines ending in LF.</param>
    /// <returns>The analysis.</returns>
    public static UpstreamTestCaseMemoryAnalysis Analyze(byte[] dump)
    {
        ArgumentNullException.ThrowIfNull(dump);

        var text = Encoding.Latin1.GetString(dump);
        var lines = text.Split('\n');
        var tracker = new UpstreamTestCaseMemoryTracker();

        // Perl reads lines, so the LF that ends the dump starts no further line.
        foreach (var line in lines.Take(text.EndsWith('\n') || text.Length == 0 ? lines.Length - 1 : lines.Length))
        {
            tracker.Read(line);
        }

        return tracker.Finish();
    }
}
