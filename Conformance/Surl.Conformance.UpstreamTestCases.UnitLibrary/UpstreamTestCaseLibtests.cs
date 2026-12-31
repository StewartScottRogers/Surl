namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Which upstream test cases are played with a libtest program (ADR-0174 decisions 3 and 5,
/// ADR-0248), and how the program's name is read from a case.
/// </summary>
public static class UpstreamTestCaseLibtests
{
    /// <summary>The file name of the one multi-program binary curl 8.21.0 links every libtest into.</summary>
    public const string ProgramFileName = UpstreamCurlLocator.LibtestProgramFileName;

    /// <summary>
    /// Says whether <paramref name="programName"/> is a program of the pinned <c>libtests</c> binary:
    /// a <c>lib</c> program. Every case that runs one is played where the binary is pinned, whatever
    /// its servers (ADR-0174 decision 5's three stages, ADR-0248).
    /// </summary>
    /// <param name="programName">The name <see cref="ProgramName"/> read, empty for a case with no tool.</param>
    /// <returns><see langword="true"/> for a <c>lib</c> program.</returns>
    public static bool IsLibtestProgram(string programName)
    {
        ArgumentNullException.ThrowIfNull(programName);
        return programName.StartsWith("lib", StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads the libtest program name a case runs: its <c>&lt;tool&gt;</c> with <c>%TESTNUMBER</c>
    /// replaced by <paramref name="number"/>, so <c>lib%TESTNUMBER</c> in test 2402 is <c>lib2402</c>.
    /// </summary>
    /// <param name="testCase">The parsed case.</param>
    /// <param name="number">The case's number.</param>
    /// <returns>The program name, or an empty string when the case names no tool.</returns>
    public static string ProgramName(UpstreamTestCase testCase, int number)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        var tool = (testCase.FindPart("client", "tool")?.Lines ?? [])
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0) ?? string.Empty;

        return tool.Replace("%TESTNUMBER", number.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
