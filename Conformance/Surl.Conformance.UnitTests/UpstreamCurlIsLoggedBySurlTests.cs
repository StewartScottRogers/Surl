using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Surl.Console;

namespace Surl.Conformance;

/// <summary>
/// <c>surl</c>'s log options (FR-031, FR-034) and its agent help (FR-035) with the pinned upstream
/// curl making the requests: what the log holds at each level of ADR-0033, that no level holds a
/// client's password in clear or in its Basic base64 form (ADR-0182), what <c>--log-file</c> receives,
/// and that curl completes a request example <c>surl --aihelp</c> prints. surl listens on port 0 and
/// the test reads the port from its <c>Listening on</c> line, except at the levels that write no such
/// line: there the test names a port, curl retries a refused connection until surl has bound it, and
/// the run is made again with another port when surl says that one is taken. Runs the published binary
/// <c>SURL_EXECUTABLE</c> names, when set. Inconclusive where no pinned build is installed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class UpstreamCurlIsLoggedBySurlTests
{
    private const string UserName = "tester";

    private const string Password = "Zq7-Pa55word-9931xk";

    private const string Body = "body-of-hello-7c1e";

    // CURLE_HTTP_RETURNED_ERROR, curl -f's answer to a 401 or 403.
    private const int HttpReturnedError = 22;

    // SurlExitCode.CouldNotWriteFile (FR-034).
    private const int CouldNotWriteFile = 23;

    private const string Listening = "Listening on http://127.0.0.1:";

    private const string ListeningPort = @"Listening on http://127\.0\.0\.1:(\d+)/";

    // SurlExitCode.BindFailed.
    private const int BindFailed = 45;

    private const int PortAttempts = 5;

    private const string PlaintextWarning = "surl: warning: --allow-plaintext-auth";

    private const string Opened = "#1 * Exchange 1 opened: http ";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static readonly string BasicValue = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{UserName}:{Password}"));

    private readonly DirectoryInfo work = Directory.CreateTempSubdirectory("surl-conformance-log-");

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteWorkDirectory() => work.Delete(recursive: true);

    [TestMethod]
    [DataRow("-s", DisplayName = "-s")]
    [DataRow("--log-level", "none", DisplayName = "--log-level none")]
    public async Task LevelNone_WritesNothingWhileCurlFetches(params string[] levelOptions)
    {
        var run = await FetchThroughSilentSurlAsync(levelOptions);

        Assert.AreEqual(string.Empty, run.Output);
        Assert.AreEqual(string.Empty, run.Error);
    }

    [TestMethod]
    [DataRow("-s", "-S", DisplayName = "-s -S")]
    [DataRow("--log-level", "error", DisplayName = "--log-level error")]
    public async Task LevelError_WritesNothingForASuccessfulFetch(params string[] levelOptions)
    {
        var run = await FetchThroughSilentSurlAsync(levelOptions);

        Assert.AreEqual(string.Empty, run.Output);
        Assert.AreEqual(string.Empty, run.Error);
    }

    [TestMethod]
    [DataRow(DisplayName = "no level option")]
    [DataRow("--log-level", "info", DisplayName = "--log-level info")]
    public async Task LevelInfo_HoldsTheListeningLineWarningsAndOpenLineButNoBytes(params string[] levelOptions)
    {
        var run = await FetchThroughSurlAsync(levelOptions);

        Assert.Contains(Listening, run.Output);
        Assert.Contains(PlaintextWarning, run.Error);
        Assert.Contains(Opened, run.Error);
        AssertLacks(run.Error, "#1 < ", "#1 > ", "Recv data", "GET /hello.txt", "Authorization", Body);
        AssertHoldsNoPassword(run.Output + run.Error);
    }

    [TestMethod]
    [DataRow("-v", DisplayName = "-v")]
    [DataRow("--log-level", "verbose", DisplayName = "--log-level verbose")]
    public async Task LevelVerbose_HoldsEveryLineWithThePasswordWithheld(params string[] levelOptions)
    {
        var run = await FetchThroughSurlAsync(levelOptions, "ended");

        Assert.Contains(Opened, run.Error);
        Assert.Contains("#1 < GET /hello.txt HTTP/1.1", run.Error);
        Assert.Contains("#1 < Authorization: Basic ****", run.Error);
        Assert.Contains("#1 > HTTP/1.1 200 OK", run.Error);
        Assert.Contains(Body, run.Error);
        AssertLacks(run.Error, "Recv data");
        AssertHoldsNoPassword(run.Output + run.Error);
    }

    [TestMethod]
    [DataRow("--trace", DisplayName = "--trace")]
    [DataRow("--trace-ascii", DisplayName = "--trace-ascii")]
    public async Task LevelTrace_DumpsTheBytesToTheTraceFileWithThePasswordWithheld(string traceOption)
    {
        var trace = Path.Combine(work.FullName, "trace.txt");

        var run = await FetchThroughSurlAsync([traceOption, trace]);

        var dump = await File.ReadAllTextAsync(trace, TestContext.CancellationToken);
        var dumped = DumpedText(dump, isHex: traceOption == "--trace");
        Assert.Contains("#1 <= Recv data, ", dump);
        Assert.Contains("#1 => Send data, ", dump);
        Assert.Contains("Authorization: Basic ****", dumped);
        Assert.Contains(Body, dumped);
        AssertLacks(run.Error, "Recv data", "Authorization", Body);
        AssertHoldsNoPassword(run.Output + run.Error + dump + dumped);
    }

    [TestMethod]
    public async Task LogLevelTrace_DumpsTheBytesToTheLogStreamWithThePasswordWithheld()
    {
        var run = await FetchThroughSurlAsync(["--log-level", "trace"], "ended");

        var dumped = DumpedText(run.Error, isHex: true);
        Assert.Contains("#1 <= Recv data, ", run.Error);
        Assert.Contains("Authorization: Basic ****", dumped);
        AssertHoldsNoPassword(run.Output + run.Error + dumped);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "wrong password, 401")]
    [DataRow(false, DisplayName = "clear text not allowed, 403")]
    public async Task RefusedLogin_LeavesThePasswordOutOfTheTraceAndTheLog(bool allowPlaintext)
    {
        var trace = Path.Combine(work.FullName, "trace.txt");
        var accountPassword = allowPlaintext ? "another-password" : Password;
        List<string> options = ["--user", $"{UserName}:{accountPassword}", "--trace-ascii", trace];
        if (allowPlaintext)
        {
            options.Add("--allow-plaintext-auth");
        }

        await using var surl = StartSurl([.. options, "--directory", work.FullName, "http://127.0.0.1:0/"]);
        var port = await ListeningPortAsync(surl);
        var curl = await CurlAsync(["-f", "-u", $"{UserName}:{Password}", $"http://127.0.0.1:{port}/"]);
        await surl.StopAsync();

        var dump = await File.ReadAllTextAsync(trace, TestContext.CancellationToken);
        var dumped = DumpedText(dump, isHex: false);
        Assert.AreEqual(HttpReturnedError, curl.ExitCode, curl.StandardError);
        Assert.Contains("Authorization: Basic ****", dumped);
        AssertHoldsNoPassword(surl.Output + surl.Error + dump + dumped);
    }

    [TestMethod]
    public async Task LogFile_ReceivesTheLogStreamAndIsAppendedToByEachRun()
    {
        var logFile = Path.Combine(work.FullName, "surl.log");
        await File.WriteAllTextAsync(logFile, "kept line\n", TestContext.CancellationToken);

        var first = await FetchThroughSurlAsync(["-v", "--log-file", logFile]);
        var afterFirst = await File.ReadAllTextAsync(logFile, TestContext.CancellationToken);
        var second = await FetchThroughSurlAsync(["-v", "--log-file", logFile]);
        var afterSecond = await File.ReadAllTextAsync(logFile, TestContext.CancellationToken);

        Assert.StartsWith("kept line\n", afterFirst);
        Assert.Contains(PlaintextWarning, afterFirst);
        Assert.Contains("#1 < GET /hello.txt HTTP/1.1", afterFirst);
        Assert.Contains("#1 < Authorization: Basic ****", afterFirst);
        Assert.StartsWith(afterFirst, afterSecond);
        Assert.Contains("#1 < GET /hello.txt HTTP/1.1", afterSecond[afterFirst.Length..]);
        foreach (var run in new[] { first, second })
        {
            Assert.Contains(Listening, run.Output);
            Assert.AreEqual(string.Empty, run.Error);
        }

        AssertHoldsNoPassword(afterSecond);
    }

    [TestMethod]
    public async Task LogFileDash_WritesTheLogStreamToStandardOutput()
    {
        var run = await FetchThroughSurlAsync(["-v", "--log-file", "-"], "ended");

        Assert.Contains("#1 < GET /hello.txt HTTP/1.1", run.Output);
        Assert.AreEqual(string.Empty, run.Error);
        AssertHoldsNoPassword(run.Output);
    }

    [TestMethod]
    [DataRow("--log-file", DisplayName = "--log-file")]
    [DataRow("--trace", DisplayName = "--trace")]
    [DataRow("--trace-ascii", DisplayName = "--trace-ascii")]
    public async Task FileThatCannotBeOpened_ExitsCouldNotWriteFileBeforeListening(string option)
    {
        var path = Path.Combine(work.FullName, "no-such-directory", "surl.log");

        await using var surl = StartSurl([option, path, "http://127.0.0.1:0/"]);
        var exitCode = await surl.Exit.WaitAsync(Patience, TestContext.CancellationToken);
        await surl.StopAsync();

        Assert.AreEqual(CouldNotWriteFile, exitCode, surl.Error);
        Assert.StartsWith($"surl: (23) Could not open {path} for {option}: ", surl.Error);
        Assert.AreEqual(string.Empty, surl.Output);
    }

    [TestMethod]
    public async Task FileThatCannotBeOpenedUnderSilent_ExitsCouldNotWriteFileAndSaysNothing()
    {
        var path = Path.Combine(work.FullName, "no-such-directory", "surl.log");

        await using var surl = StartSurl(["-s", "--log-file", path, "http://127.0.0.1:0/"]);
        var exitCode = await surl.Exit.WaitAsync(Patience, TestContext.CancellationToken);
        await surl.StopAsync();

        Assert.AreEqual(CouldNotWriteFile, exitCode);
        Assert.AreEqual(string.Empty, surl.Output + surl.Error);
    }

    [TestMethod]
    [DataRow("Serve HTTP", "", DisplayName = "Serve HTTP")]
    [DataRow("For a test: make every POST /orders answer 201", "created", DisplayName = "POST /orders answers 201")]
    public async Task AiHelpExample_ItsSurlServesAndCurlCompletesItsRequest(string title, string expectedInOutput)
    {
        var help = new StringWriter();
        var helpExitCode = await Program.RunAsync(
            ["--aihelp", "http"], help, TextWriter.Null, TestContext.CancellationToken);
        var lines = help.ToString().ReplaceLineEndings("\n").Split('\n');
        var heading = Array.IndexOf(lines, $"### {title}");
        Assert.IsGreaterThanOrEqualTo(0, heading, help.ToString());

        // The printed command lines quote no argument, so a space separates arguments.
        var surlArguments = lines.Skip(heading).First(line => line.StartsWith("surl ", StringComparison.Ordinal)).Split(' ')[1..];
        var curlArguments = lines.Skip(heading).First(line => line.StartsWith("curl ", StringComparison.Ordinal)).Split(' ')[1..];
        await using var surl = StartSurl(surlArguments);
        var port = (await ListeningPortAsync(surl)).ToString(CultureInfo.InvariantCulture);
        var curl = await CurlAsync([.. curlArguments.Select(argument => argument.Replace("<port>", port, StringComparison.Ordinal))]);
        await surl.StopAsync();

        Assert.AreEqual(0, helpExitCode);
        Assert.AreEqual(0, curl.ExitCode, curl.StandardError + surl.Error);
        Assert.Contains(expectedInOutput, Encoding.UTF8.GetString(curl.StandardOutput));
        Assert.Contains($"Listening on http://127.0.0.1:{port}/", surl.Output);
    }

    // Starts surl with an account, the level options and a directory holding hello.txt on a port surl
    // chooses, has curl fetch the file with the account's password, waits for awaitedInLog on stderr, or
    // on stdout where --log-file - sends the log there,
    // and stops surl.
    private async Task<(string Output, string Error)> FetchThroughSurlAsync(string[] logOptions, string awaitedInLog = "")
    {
        await using var surl = StartSurl(await ServingHelloAsync(logOptions, port: 0));
        var curl = await FetchHelloAsync(await ListeningPortAsync(surl));
        await SurlOnLoopback.WaitUntilAsync(
            () => (surl.Output + surl.Error).Contains(awaitedInLog, StringComparison.Ordinal),
            () => $"surl's log did not hold \"{awaitedInLog}\". surl stdout and stderr:{Environment.NewLine}{surl.Output}{surl.Error}",
            TestContext.CancellationToken);
        await surl.StopAsync();

        AssertFetchedHello(curl, surl.Error);
        return (surl.Output, surl.Error);
    }

    // As FetchThroughSurlAsync, for a level at which surl writes no Listening line: the test has to
    // name the port, another process can take it before surl binds it, and the fetch is then made
    // again with another.
    private async Task<(string Output, string Error)> FetchThroughSilentSurlAsync(string[] logOptions)
    {
        for (var attempt = 1; ; attempt++)
        {
            var port = FreePort();
            await using var surl = StartSurl(await ServingHelloAsync(logOptions, port));
            var curl = await FetchHelloAsync(port);
            var portWasTaken = await SaysThePortIsTakenAsync(surl);
            await surl.StopAsync();
            if (!portWasTaken || attempt == PortAttempts)
            {
                AssertFetchedHello(curl, surl.Error);
                return (surl.Output, surl.Error);
            }
        }
    }

    private async Task<string[]> ServingHelloAsync(string[] logOptions, int port)
    {
        var served = work.CreateSubdirectory("served");
        await File.WriteAllTextAsync(Path.Combine(served.FullName, "hello.txt"), Body + "\n", TestContext.CancellationToken);
        return
        [
            .. logOptions, "--user", $"{UserName}:{Password}", "--allow-plaintext-auth",
            "--directory", served.FullName, $"http://127.0.0.1:{port}/",
        ];
    }

    private Task<UpstreamCurlRunResult> FetchHelloAsync(int port) =>
        CurlAsync(["-f", "-u", $"{UserName}:{Password}", $"http://127.0.0.1:{port}/hello.txt"]);

    private static void AssertFetchedHello(UpstreamCurlRunResult curl, string surlError)
    {
        Assert.AreEqual(0, curl.ExitCode, curl.StandardError + surlError);
        Assert.AreEqual(Body + "\n", Encoding.UTF8.GetString(curl.StandardOutput));
    }

    // The port surl chose for :0, read from its Listening line, so no port is given up before surl binds it.
    private async Task<int> ListeningPortAsync(RunningSurl surl)
    {
        await SurlOnLoopback.WaitUntilAsync(
            () => surl.Exit.IsCompleted || Regex.IsMatch(surl.Output, ListeningPort),
            () => $"surl wrote no Listening line. surl stderr:{Environment.NewLine}{surl.Error}",
            TestContext.CancellationToken);
        var line = Regex.Match(surl.Output, ListeningPort);
        Assert.IsTrue(line.Success, surl.Error);
        return int.Parse(line.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    // surl says a port is taken by exiting 45, with "Address already in use" where its level writes
    // errors. Any other 45 message is another failure, and is not tried again.
    private static async Task<bool> SaysThePortIsTakenAsync(RunningSurl surl) =>
        surl.Exit.IsCompleted
        && await surl.Exit == BindFailed
        && (surl.Error.Length == 0 || surl.Error.Contains("Address already in use", StringComparison.Ordinal));

    // --max-time and --retry-max-time end a request that whoever else holds a named port never answers,
    // inside the runner's 30 seconds, so that the run can be made again with another port.
    private Task<UpstreamCurlRunResult> CurlAsync(string[] arguments) =>
        PinnedUpstreamCurl.RunAsync(
            TestContext,
            [
                "-sS", "--retry", "10", "--retry-delay", "1", "--retry-connrefused",
                "--max-time", "10", "--retry-max-time", "10", .. arguments,
            ]);

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private static void AssertHoldsNoPassword(string log)
    {
        var basicOfPasswordAlone = Convert.ToBase64String(Encoding.UTF8.GetBytes(Password));
        AssertLacks(log, Password, BasicValue.TrimEnd('='), basicOfPasswordAlone.TrimEnd('='));
    }

    private static void AssertLacks(string log, params string[] texts)
    {
        foreach (var text in texts)
        {
            Assert.DoesNotContain(text, log);
        }
    }

    // The characters a dump's rows carry, joined, so that text split across rows is still found
    // (ADR-0033 section 4: --trace rows are an offset, 16 hex bytes and characters; --trace-ascii
    // rows an offset and characters).
    private static string DumpedText(string dump, bool isHex)
    {
        var text = new StringBuilder();
        foreach (var line in dump.ReplaceLineEndings("\n").Split('\n'))
        {
            var colon = line.IndexOf(": ", StringComparison.Ordinal);
            if (colon < 4 || !line[..colon].All(char.IsAsciiHexDigit))
            {
                continue;
            }

            var row = line[(colon + 2)..];
            if (!isHex)
            {
                text.Append(row);
                continue;
            }

            foreach (var hex in row[..48].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                text.Append((char)Convert.ToByte(hex, 16));
            }
        }

        return text.ToString();
    }

    private static RunningSurl StartSurl(string[] arguments) =>
        PublishedSurlProcess.ConfiguredExecutablePath is { } executablePath
            ? RunningSurl.Publish(executablePath, arguments)
            : RunningSurl.InProcess(arguments);

    // surl running without waiting for a status line, which -s never writes, keeping both its streams.
    private sealed class RunningSurl : IAsyncDisposable
    {
        private readonly CapturingWriter output = new();
        private readonly CapturingWriter error = new();
        private Func<Task> stopAsync = () => Task.CompletedTask;
        private bool stopped;

        public Task<int> Exit { get; private set; } = null!;

        public string Output => output.Text;

        public string Error => error.Text;

        public static RunningSurl InProcess(string[] arguments)
        {
            var surl = new RunningSurl();
            var stop = new CancellationTokenSource();
            surl.Exit = Program.RunAsync(arguments, surl.output, surl.error, stop.Token);
            surl.stopAsync = async () =>
            {
                await stop.CancelAsync();
                await surl.Exit;
                stop.Dispose();
            };
            return surl;
        }

        public static RunningSurl Publish(string executablePath, string[] arguments)
        {
            var surl = new RunningSurl();
            var startInfo = new ProcessStartInfo(executablePath, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            var process = new Process { StartInfo = startInfo };
            process.OutputDataReceived += (_, line) => surl.output.WriteReceived(line.Data);
            process.ErrorDataReceived += (_, line) => surl.error.WriteReceived(line.Data);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            surl.Exit = ExitCodeOfAsync(process);
            surl.stopAsync = async () =>
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                await surl.Exit;
                process.Dispose();
            };
            return surl;
        }

        public async Task StopAsync()
        {
            if (!stopped)
            {
                stopped = true;
                await stopAsync();
            }
        }

        public async ValueTask DisposeAsync() => await StopAsync();

        private static async Task<int> ExitCodeOfAsync(Process process)
        {
            // Returns once the redirected streams have been read to their end.
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
    }

    // A thread-safe writer that keeps everything written to it.
    private sealed class CapturingWriter : StringWriter
    {
        private readonly Lock writeLock = new();

        public string Text
        {
            get
            {
                lock (writeLock)
                {
                    return ToString();
                }
            }
        }

        public void WriteReceived(string? line)
        {
            if (line is not null)
            {
                Write(line + Environment.NewLine);
            }
        }

        public override void Write(char value) => Write(value.ToString());

        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

        public override void Write(string? value)
        {
            lock (writeLock)
            {
                base.Write(value);
            }
        }
    }
}
