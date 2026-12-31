using System.Text;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// How upstream's runtests runs curl for a test case (<c>singletest_prepare</c>,
/// <c>singletest_setenv</c> and <c>singletest_run</c> in <c>tests/runner.pm</c> at tag
/// <c>curl-8_21_0</c>): curl's arguments, its standard input, the files created before the run
/// and the environment variables set for it.
/// </summary>
/// <remarks>
/// The arguments are <c>-q</c> unless the command's <c>option</c> says <c>no-q</c>;
/// <c>--output %LOGDIR/curl&lt;N&gt;.out</c> unless the option says <c>no-output</c>, or the case
/// verifies stdout and the option does not say <c>force-output</c>; <c>--include</c> unless the
/// option says <c>no-include</c>; <c>--trace %LOGDIR/trace&lt;N&gt;</c> when the option says
/// <c>binary-trace</c>, else <c>--trace-ascii</c> to the same file; <c>--trace-time</c>; then the
/// case's <c>&lt;command&gt;</c> lines joined with spaces, newlines removed, split as the shell
/// splits them (<see cref="UpstreamTestCaseShellWords"/>), or <c>-</c> when the case has no
/// command.
/// </remarks>
/// <param name="Arguments">curl's arguments, each one argument, unquoted.</param>
/// <param name="StandardInput">The bytes of <c>&lt;stdin&gt;</c>, empty when the case has none.</param>
/// <param name="Files">The files <c>&lt;file&gt;</c> to <c>&lt;file4&gt;</c> create, in that order.</param>
/// <param name="Environment">
/// <c>CURL_FORCETIME</c> set to <c>1</c>, as runtests' <c>runner_init</c> sets it for every case (a debug
/// build then signs with the time 0), <c>CURL_MEMDEBUG</c> naming <c>%LOGDIR/memdump</c>, which it also
/// sets for every case unless the command's <c>option</c> says <c>no-memdebug</c> (a <c>TrackMemory</c>
/// build writes its memory dump there), and the variables <c>&lt;setenv&gt;</c> sets, by name; a line naming
/// a variable with no <c>=</c>, which runtests removes, sets it empty.
/// </param>
/// <param name="OutputFile">The file <c>--output</c> names, whether or not it is passed: the file the reply's <c>&lt;data&gt;</c> is checked against.</param>
/// <param name="StandardOutputFile">
/// <c>%LOGDIR/stdout&lt;N&gt;</c>, where runtests redirects curl's stdout; a case's verify
/// section may name it as a <c>&lt;file&gt;</c>, so write curl's stdout there.
/// </param>
/// <param name="StandardErrorFile"><c>%LOGDIR/stderr&lt;N&gt;</c>, likewise for curl's stderr.</param>
public sealed record UpstreamTestCaseCommandLine(
    IReadOnlyList<string> Arguments,
    byte[] StandardInput,
    IReadOnlyList<UpstreamTestCaseClientFile> Files,
    IReadOnlyDictionary<string, string> Environment,
    string OutputFile,
    string StandardOutputFile,
    string StandardErrorFile)
{
    /// <summary>The name, inside <c>%LOGDIR</c>, of the file <c>CURL_MEMDEBUG</c> names.</summary>
    public const string MemoryDumpFileName = "memdump";

    private static readonly string[] FileParts = ["file", "file1", "file2", "file3", "file4"];

    /// <summary>
    /// Builds what runtests runs for case <paramref name="number"/>.
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="testCase">The case, parsed with the run's variables (<c>%LOGDIR</c> among them).</param>
    /// <param name="logDirectory">The run's <c>%LOGDIR</c>, with <c>/</c> separators.</param>
    /// <returns>The command line.</returns>
    /// <exception cref="FormatException">The command has an unclosed quote, or a file part has no <c>name</c>.</exception>
    /// <param name="onWindows">
    /// Whether the run is on Windows; <see langword="null"/> asks the operating system. Off Windows
    /// .NET encodes each argument and environment value as UTF-8, so a value whose Latin-1 bytes (the
    /// case file's bytes) are valid UTF-8 is passed as the string those bytes decode to, and curl
    /// receives the case's bytes, as it does from runtests' shell. On Windows the values stay as read.
    /// </param>
    public static UpstreamTestCaseCommandLine Build(int number, UpstreamTestCase testCase, string logDirectory, bool? onWindows = null)
    {
        ArgumentNullException.ThrowIfNull(testCase);
        ArgumentNullException.ThrowIfNull(logDirectory);

        var outputFile = $"{logDirectory}/curl{number}.out";
        var keepAsRead = onWindows ?? OperatingSystem.IsWindows();
        var passCaseBytes = keepAsRead ? (Func<string, string>)(value => value) : DecodeCaseBytesAsUtf8;

        return new UpstreamTestCaseCommandLine(
            BuildArguments(number, testCase, logDirectory, outputFile).Select(passCaseBytes).ToList(),
            ReadStandardInput(testCase),
            ReadFiles(testCase),
            ReadEnvironment(number, testCase, logDirectory).ToDictionary(setting => setting.Key, setting => passCaseBytes(setting.Value), StringComparer.Ordinal),
            outputFile,
            $"{logDirectory}/stdout{number}",
            $"{logDirectory}/stderr{number}");
    }

    /// <summary>
    /// Says whether the reply's <c>&lt;data&gt;</c> is checked against the program's standard output rather than
    /// the <c>--output</c> file: a <c>&lt;tool&gt;</c> program is run without curl's options, so no output file is
    /// ever written and a libtest's received body goes to its standard output (BL-2359).
    /// </summary>
    /// <param name="testCase">The parsed case.</param>
    /// <returns><see langword="true"/> when the case names a tool.</returns>
    public static bool ChecksReplyDataAgainstStandardOutput(UpstreamTestCase testCase)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        return testCase.FindPart("client", "tool") is not null;
    }

    private static string DecodeCaseBytesAsUtf8(string latin1Text)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(Encoding.Latin1.GetBytes(latin1Text));
        }
        catch (DecoderFallbackException)
        {
            return latin1Text;
        }
    }

    private static List<string> BuildArguments(int number, UpstreamTestCase testCase, string logDirectory, string outputFile)
    {
        var command = testCase.FindPart("client", "command");
        var option = command?.Attributes.GetValueOrDefault("option") ?? string.Empty;
        var arguments = new List<string>();
        // runtests runs a <tool> program with the command's words alone: the options it puts before curl's
        // words (-q, --output, --trace-ascii ...) are curl's, and a libtest would read them as its URL and arguments.
        if (testCase.FindPart("client", "tool") is not null)
        {
            arguments.AddRange(command is null ? ["-"] : UpstreamTestCaseShellWords.Split(JoinCommandLines(command)));

            return arguments;
        }

        AddIf(arguments, !option.Contains("no-q", StringComparison.Ordinal), "-q");
        AddIf(arguments, WritesOutputFile(testCase, option), "--output", outputFile);
        AddIf(arguments, !option.Contains("no-include", StringComparison.Ordinal), "--include");
        arguments.Add(option.Contains("binary-trace", StringComparison.Ordinal) ? "--trace" : "--trace-ascii");
        arguments.Add($"{logDirectory}/trace{number}");
        arguments.Add("--trace-time");
        arguments.AddRange(command is null ? ["-"] : UpstreamTestCaseShellWords.Split(JoinCommandLines(command)));

        return arguments;
    }

    private static byte[] ReadStandardInput(UpstreamTestCase testCase) =>
        testCase.FindPart("client", "stdin")?.ContentWithNewlineAttributes(UpstreamTestCaseNewlineRule.CutThenForceCrlf) ?? [];

    private static void AddIf(List<string> arguments, bool condition, params string[] added)
    {
        if (condition)
        {
            arguments.AddRange(added);
        }
    }

    private static bool WritesOutputFile(UpstreamTestCase testCase, string option) =>
        !option.Contains("no-output", StringComparison.Ordinal)
        && (testCase.FindPart("verify", "stdout") is null || option.Contains("force-output", StringComparison.Ordinal));

    private static string JoinCommandLines(UpstreamTestCasePart command) =>
        string.Join(' ', command.Lines).Replace("\n", string.Empty, StringComparison.Ordinal);

    private static List<UpstreamTestCaseClientFile> ReadFiles(UpstreamTestCase testCase)
    {
        var parts = testCase.FindSection("client")?.Parts ?? [];

        // getpart returns the text of every part with the name, so two <file> parts (test 329) make one
        // file under the first part's name; the first part also decides whether the file is made at all.
        return FileParts
            .Select(name => parts.Where(part => part.Name == name).ToList())
            .Where(sameName => sameName.Count > 0 && (sameName[0].Lines.Count > 0 || sameName[0].IsSet("name")))
            .Select(ToClientFile)
            .ToList();
    }

    private static UpstreamTestCaseClientFile ToClientFile(List<UpstreamTestCasePart> sameName) =>
        sameName[0].IsSet("name")
            ? new UpstreamTestCaseClientFile(sameName[0].Attributes["name"], sameName.SelectMany(part => part.ContentWithNewlineAttributes(UpstreamTestCaseNewlineRule.CutThenForceCrlf)).ToArray())
            : throw new FormatException($"<{sameName[0].Name}> has no name attribute.");

    // runtests' runner_init sets CURL_MEMDEBUG for every case and runner.pm removes it for a no-memdebug command.
    private static void AddMemoryDump(Dictionary<string, string> environment, UpstreamTestCase testCase, string logDirectory)
    {
        var option = testCase.FindPart("client", "command")?.Attributes.GetValueOrDefault("option") ?? string.Empty;
        if (!option.Contains("no-memdebug", StringComparison.Ordinal))
        {
            environment["CURL_MEMDEBUG"] = $"{logDirectory}/{MemoryDumpFileName}";
        }
    }

    private static Dictionary<string, string> ReadEnvironment(int number, UpstreamTestCase testCase, string logDirectory)
    {
        // runtests' runner_init sets this for every case: a debug build takes the time to be 0, which the
        // AWS SigV4 cases 439 and 3222 expect (BL-3194). A release build never reads it.
        var environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["CURL_FORCETIME"] = "1" };
        AddMemoryDump(environment, testCase, logDirectory);
        // runtests puts the case's number in CURL_TESTNUM; a libtest reads it as its test number, and a program
        // that several cases share (lib544 for 545, lib1571 for 1574) picks its request by it (BL-2360).
        if (testCase.FindPart("client", "tool") is not null)
        {
            environment["CURL_TESTNUM"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // getpart reads every <setenv> part, so test 433 gets COLUMNS from its second one beside the first.
        var lines = (testCase.FindSection("client")?.Parts ?? []).Where(part => part.Name == "setenv").SelectMany(part => part.Lines);

        foreach (var line in lines)
        {
            AddSetting(environment, line.TrimEnd('\n'));
        }

        return environment;
    }

    private static void AddSetting(Dictionary<string, string> environment, string line)
    {
        if (line.Length == 0)
        {
            return;
        }

        var equals = line.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            environment[line] = string.Empty;
        }
        else
        {
            environment[line[..equals]] = line[(equals + 1)..];
        }
    }
}
