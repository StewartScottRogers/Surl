using System.Text;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// With <c>--directory</c>, an <c>mcp+stdio:</c> session holds the directory's lock as the other modes do
/// (ADR-0031 decisions 3, 4 and 7).
/// </summary>
[TestClass]
public sealed class McpStdioDirectoryLockTests
{
    private const string InitializeLine =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}\n";

    private readonly InMemoryContentFileSystem dataDirectory = new(TimeProvider.System);

    private readonly List<string> locksTaken = [];

    private int locksReleased;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_ADirectoryAnotherInstanceHolds_IsRefusedWithDataDirectoryInUseAndServesNothing()
    {
        var (failure, output, log) = await ServeAsync(_ => true, DataDirectoryLockOutcome.InUse, "--directory", "served");

        Assert.AreEqual(SurlExitCode.DataDirectoryInUse, failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { "(124) Directory served is in use by another surl process" }, failure.Lines.ToArray());
        Assert.AreEqual(string.Empty, output);
        Assert.AreEqual(string.Empty, log);
    }

    [TestMethod]
    public async Task ServeAsync_AFreeDirectory_HoldsItsLockUntilTheSessionEnds()
    {
        var releasedWhenTheSessionStarted = -1;
        var events = new ActingEventPublisher(surlEvent =>
        {
            if (surlEvent is ExchangeStartedEvent)
            {
                releasedWhenTheSessionStarted = locksReleased;
            }
        });

        var (failure, output, _) = await ServeAsync(_ => true, Take, events, "--directory", "served");

        Assert.IsNull(failure);
        Assert.Contains("\"id\":1", output);
        CollectionAssert.AreEqual(new[] { "served" }, locksTaken);
        Assert.AreEqual(0, releasedWhenTheSessionStarted);
        Assert.AreEqual(1, locksReleased);
    }

    [TestMethod]
    public async Task ServeAsync_RecordsThatCannotBeLoaded_ReleasesTheLock()
    {
        var stateFolder = Path.Join(Path.GetFullPath("served"), ".surl");
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));
        dataDirectory.CreateDirectory(stateFolder);
        await using (var file = dataDirectory.CreateFileForAsyncWrite(Path.Join(stateFolder, "owners")))
        {
            await file.WriteAsync("not records\n"u8.ToArray(), TestContext.CancellationToken);
        }

        var (failure, _, _) = await ServeAsync(_ => true, Take, "--directory", "served");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        Assert.AreEqual(1, locksReleased);
    }

    [TestMethod]
    public async Task ServeAsync_ADirectoryThatCannotBeOpened_IsRefusedBeforeTheLockIsTaken()
    {
        var (failure, output, _) = await ServeAsync(_ => false, Take, "--directory", "served");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { "(37) Could not open directory served" }, failure.Lines.ToArray());
        Assert.AreEqual(string.Empty, output);
        Assert.IsEmpty(locksTaken);
    }

    [TestMethod]
    public async Task ServeAsync_NoDirectory_TakesNoLock()
    {
        var (failure, _, _) = await ServeAsync(_ => false, DataDirectoryLockOutcome.InUse);

        Assert.IsNull(failure);
        Assert.IsEmpty(locksTaken);
    }

    [TestMethod]
    public async Task ServeAsync_NoLockSeams_TakesTheDirectorysLockOnDisk()
    {
        var directory = Directory.CreateTempSubdirectory("surl-mcp-stdio-lock-").FullName;
        try
        {
            SurlStartFailure? whileHeld;
            using (DataDirectoryLock.Take(directory).Holder)
            {
                whileHeld = await ServeOnDiskAsync(directory);
            }

            var afterRelease = await ServeOnDiskAsync(directory);
            var afterTheSession = DataDirectoryLock.Take(directory);
            afterTheSession.Holder?.Dispose();

            Assert.AreEqual(SurlExitCode.DataDirectoryInUse, whileHeld!.ExitCode);
            Assert.IsNull(afterRelease);
            Assert.IsNull(afterTheSession.FailureMessage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private async Task<SurlStartFailure?> ServeOnDiskAsync(string directory)
    {
        using var input = new MemoryStream();
        using var output = new MemoryStream();

        return await McpStdioComposition.ServeAsync(
            Parse("--directory", directory), TimeProvider.System, input, output, TextWriter.Null, TestContext.CancellationToken);
    }

    private Task<(SurlStartFailure? Failure, string Output, string Log)> ServeAsync(
        Func<string, bool> canOpen, Func<string, DataDirectoryLockOutcome> takeLock, params string[] options) =>
        ServeAsync(canOpen, takeLock, DiscardingSurlEventPublisher.Instance, options);

    private async Task<(SurlStartFailure? Failure, string Output, string Log)> ServeAsync(
        Func<string, bool> canOpen, Func<string, DataDirectoryLockOutcome> takeLock, ISurlEventPublisher events, params string[] options)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(InitializeLine));
        using var output = new MemoryStream();
        var log = new StringWriter();

        var failure = await McpStdioComposition.ServeAsync(
            Parse(options), TimeProvider.System, input, output, log, TestContext.CancellationToken,
            events, dataDirectory, canOpen, takeLock);

        return (failure, Encoding.UTF8.GetString(output.ToArray()), log.ToString());
    }

    private DataDirectoryLockOutcome Take(string directory)
    {
        locksTaken.Add(directory);
        return DataDirectoryLockOutcome.Taken(new Release(this));
    }

    private static SurlCommandLine Parse(params string[] options) =>
        CommandLineParser.Parse(["mcp+stdio:", .. options], ["mcp+stdio"]).CommandLine!;

    private sealed class ActingEventPublisher(Action<SurlEvent> onPublish) : ISurlEventPublisher
    {
        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => onPublish(surlEvent);
    }

    private sealed class Release(McpStdioDirectoryLockTests test) : IDisposable
    {
        public void Dispose() => test.locksReleased++;
    }
}
