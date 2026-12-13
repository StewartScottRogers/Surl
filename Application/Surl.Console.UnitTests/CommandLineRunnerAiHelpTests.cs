using System.Globalization;
using Surl.Cli;
using Surl.Cli.Help;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Protocol.Abstractions;

namespace Surl.Console;

/// <summary>
/// ADR-0046 decision 9's <c>Surl.Console</c> checks: every registered scheme has exactly one
/// <c>--aihelp</c> protocol topic, every protocol topic's schemes are registered, and every
/// <c>--aihelp</c> example writes what it shows when run through <see cref="CommandLineRunner"/>.
/// </summary>
[TestClass]
public sealed class CommandLineRunnerAiHelpTests
{
    private const string PortPlaceholder = "<port>";

    private const string PathPlaceholder = "<path>";

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Examples =>
        AiHelpExamples.All.Select(example => new object[] { example.Topic, example.Title });

    [TestMethod]
    public void RegisteredSchemes_AreEachClaimedByExactlyOneProtocolTopic()
    {
        var registeredSchemes = ComposeRegisteredSchemes();

        foreach (var scheme in registeredSchemes)
        {
            var claimingTopics = AiHelpTopics.All
                .Where(topic => topic.Schemes.Contains(scheme, StringComparer.Ordinal))
                .Select(topic => topic.Name)
                .ToArray();
            Assert.HasCount(
                1,
                claimingTopics,
                $"Scheme \"{scheme}\" is claimed by the --aihelp topics [{string.Join(", ", claimingTopics)}], not by exactly one.");
        }
    }

    [TestMethod]
    public void ProtocolTopics_ClaimOnlyRegisteredSchemes()
    {
        var registeredSchemes = ComposeRegisteredSchemes().ToHashSet(StringComparer.Ordinal);

        var unregistered = AiHelpTopics.All
            .SelectMany(topic => topic.Schemes
                .Where(scheme => !registeredSchemes.Contains(scheme))
                .Select(scheme => $"{topic.Name}: {scheme}"))
            .ToArray();

        Assert.IsEmpty(unregistered, $"Topics claim schemes no registered server serves: {string.Join(", ", unregistered)}.");
    }

    [TestMethod]
    [DynamicData(nameof(Examples))]
    public async Task RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows(string topic, string title)
    {
        var example = AiHelpExamples.All.Single(candidate => candidate.Topic == topic && candidate.Title == title);
        var dataDirectory = Path.Join(Path.GetTempPath(), "surl-aihelp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDirectory);
        try
        {
            var (exitCode, output, error) = await RunExampleAsync(example, dataDirectory);

            Assert.AreEqual(example.ExitCode, exitCode, "exit code");
            CollectionAssert.AreEqual(Substitute(example.Output, dataDirectory), output, "stdout lines");
            CollectionAssert.AreEqual(Substitute(example.Error, dataDirectory), error, "stderr lines");
        }
        finally
        {
            Directory.Delete(dataDirectory, recursive: true);
        }
    }

    // The original servers' schemes and the extended ones', each claimed by a protocol topic
    // (ADR-0046 decision 9, ADR-0083 decision 8).
    private static IReadOnlyList<string> ComposeRegisteredSchemes()
    {
        var runner = new CommandLineRunner(
            _ => new FakeListenerFactory(),
            _ => true,
            _ => DataDirectoryLockOutcome.NoLock,
            TimeProvider.System,
            environmentVariables: FakeEnvironmentVariableReader.Empty);
        return [.. runner.ComposeRegisteredSchemes(), .. runner.ComposeExtendedSchemes()];
    }

    private static string[] Substitute(IEnumerable<string> lines, string dataDirectory) =>
        [.. lines.Select(line => line
            .Replace(PortPlaceholder, FakeListenerFactory.BoundPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace(PathPlaceholder, dataDirectory, StringComparison.Ordinal))];

    private static DataDirectoryLockOutcome TakeLockAsThePreconditionSays(AiHelpExamplePrecondition precondition, string path) =>
        precondition == AiHelpExamplePrecondition.DataDirectoryHeldByAnotherSurl
            ? DataDirectoryLockOutcome.InUse(path)
            : DataDirectoryLockOutcome.Taken(new FakeLockHolder());

    // The files AiHelpExamplePrecondition.KeytabAndUserFileExist, MailboxFileExists, HostKeyFileExists and ControlTokenFileExists name; no
    // other example reads a start file.
    private static byte[] ReadStartFileAsThePreconditionSays(string path) => path switch
    {
        "http.keytab" => TestKeytabFiles.AesOnly,
        "users.txt" => "alice:secret\n"u8.ToArray(),
        "host.key" => TestSshKeyFiles.Rsa2048,
        "token.txt" => "control-token-0123456789-abcdefghij\n"u8.ToArray(),
        "mailboxes.csv" => "address,password\nann@example.com,secret\n"u8.ToArray(),
        _ => throw new FileNotFoundException(path),
    };

    // The file AiHelpExamplePrecondition.ConfigFileExists names.
    private static readonly FakeConfigFileSource ConfigFileAsThePreconditionSays =
        new(new Dictionary<string, string> { ["surl.cfg"] = "url = http://127.0.0.1:0/\n" });

    private static string[] SplitLines(string text) =>
        text.Length == 0 ? [] : text.TrimEnd('\n').Split('\n').Select(line => line.TrimEnd('\r')).ToArray();

    private async Task<(SurlExitCode ExitCode, string[] Output, string[] Error)> RunExampleAsync(
        AiHelpExample example, string dataDirectory)
    {
        var factory = new FakeListenerFactory();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var running = new CommandLineRunner(
                _ => factory,
                DataDirectoryProbe.CanOpen,
                path => TakeLockAsThePreconditionSays(example.Precondition, path),
                TimeProvider.System,
                readStartFile: ReadStartFileAsThePreconditionSays,
                configFiles: ConfigFileAsThePreconditionSays)
            .RunAsync(Substitute(example.Arguments, dataDirectory), output, error, stop.Token);
        if (example.ServesUntilStopped)
        {
            await WaitForListenerOrFailAsync(
                factory.AcceptStarted.Task, running, error, ListenerDeadline, TimeProvider.System, TestContext.CancellationToken);
            await stop.CancelAsync();
        }

        var exitCode = await running;
        return (exitCode, SplitLines(output.ToString()), SplitLines(error.ToString()));
    }

    private static readonly TimeSpan ListenerDeadline = TimeSpan.FromSeconds(60);

    // Waits until the example's listener is up. Fails the test at once, with the run's exit code and
    // standard error, when the run completes first (a refused start), and fails when neither happens
    // before the deadline, so a start that never listens cannot hang the suite (BL-2907).
    private static async Task WaitForListenerOrFailAsync(
        Task listening,
        Task<SurlExitCode> running,
        StringWriter error,
        TimeSpan deadline,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        Task first;
        try
        {
            first = await Task.WhenAny(listening, running).WaitAsync(deadline, timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            Assert.Fail($"The example's listener did not start within {deadline}, and the run had not finished.");
            return;
        }

        if (!listening.IsCompleted && ReferenceEquals(first, running))
        {
            Assert.Fail($"surl finished before its listener started: exit code {await running}, standard error: {error}");
        }
    }

    [TestMethod]
    public async Task WaitForListenerOrFail_RunCompletesBeforeListening_FailsWithExitCodeAndStandardError()
    {
        using var error = new StringWriter();
        var factory = new FakeListenerFactory();
        using var output = new StringWriter();
        var runner = new CommandLineRunner(_ => factory, _ => true, _ => DataDirectoryLockOutcome.NoLock, TimeProvider.System);
        var running = runner.RunAsync(["--no-such-option-bl2907"], output, error, TestContext.CancellationToken);

        var failure = await Assert.ThrowsExactlyAsync<AssertFailedException>(() =>
            WaitForListenerOrFailAsync(
                factory.AcceptStarted.Task, running, error, ListenerDeadline, TimeProvider.System, TestContext.CancellationToken));

        var exitCode = await running;
        Assert.AreNotEqual(SurlExitCode.Ok, exitCode);
        StringAssert.Contains(failure.Message, "exit code " + exitCode);
        Assert.IsGreaterThan(0, error.ToString().Length);
        StringAssert.Contains(failure.Message, error.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task WaitForListenerOrFail_NeitherListensNorCompletes_FailsAtTheDeadline()
    {
        using var error = new StringWriter();
        var never = new TaskCompletionSource<SurlExitCode>();

        var failure = await Assert.ThrowsExactlyAsync<AssertFailedException>(() =>
            WaitForListenerOrFailAsync(
                new TaskCompletionSource().Task,
                never.Task,
                error,
                TimeSpan.FromMilliseconds(200),
                TimeProvider.System,
                TestContext.CancellationToken));

        StringAssert.Contains(failure.Message, "did not start");
    }

    [TestMethod]
    public async Task WaitForListenerOrFail_ListenerComesUp_ReturnsWithoutFailing()
    {
        using var error = new StringWriter();
        var never = new TaskCompletionSource<SurlExitCode>();

        await WaitForListenerOrFailAsync(
            Task.CompletedTask, never.Task, error, ListenerDeadline, TimeProvider.System, TestContext.CancellationToken);
    }
}
