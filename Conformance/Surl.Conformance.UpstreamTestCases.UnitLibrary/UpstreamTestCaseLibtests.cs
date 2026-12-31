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
    /// The arguments a case's <c>&lt;precheck&gt;</c> gives its libtest program
    /// (<see cref="IsCheckPrecheck"/>); the program's name goes in front of them.
    /// </summary>
    public static IReadOnlyList<string> CheckArguments { get; } = ["check"];

    /// <summary>
    /// Says whether the case's <c>&lt;precheck&gt;</c> is <c>%LIBTESTS lib%TESTNUMBER check</c>
    /// and its tool is that same program, so that running the program with
    /// <see cref="CheckArguments"/> before the case answers it (ADR-0252).
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="testCase">The case, its <c>%LIBTESTS</c> and <c>%TESTNUMBER</c> still written.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsCheckPrecheck(int number, UpstreamTestCase testCase)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        return testCase.FindPart("client", "precheck") is { Lines: [var line] }
            && line.TrimEnd('\n') == "%LIBTESTS lib%TESTNUMBER check"
            && ProgramName(testCase, number) == string.Create(System.Globalization.CultureInfo.InvariantCulture, $"lib{number}");
    }

    /// <summary>
    /// Reads what the program did with <see cref="CheckArguments"/>, as runtests reads a precheck
    /// command: a case is skipped when it wrote to stdout, or else did not exit zero.
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="check">The program's run.</param>
    /// <returns>
    /// <see langword="null"/> when the case goes on, else its result: skipped
    /// <c>precheck:&lt;the output's first line&gt;</c>, or <c>precheck:precheck command error</c>.
    /// </returns>
    public static UpstreamTestCaseResult? FindCheckSkip(int number, UpstreamTestCaseClientRun check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var output = System.Text.Encoding.UTF8.GetString(check.StandardOutput);
        if (output.Length == 0 && check.ExitCode != 0)
        {
            output = "precheck command error";
        }

        return output.Length == 0
            ? null
            : UpstreamTestCaseResult.Skip(number, UpstreamTestCaseSkipReasons.PrecheckSaid(output));
    }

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
