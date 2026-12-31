using System.Text;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// With <c>--directory</c>, an <c>mcp+stdio:</c> session serves the owners and peer links the other modes keep
/// (ADR-0241 decision 2, ADR-0242 decision 9).
/// </summary>
[TestClass]
public sealed class McpStdioContentRecordsTests
{
    private const string InitializeLine =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}\n";

    private static readonly string StateFolder = Path.Join(Path.GetFullPath("served"), ".surl");

    private readonly InMemoryContentFileSystem dataDirectory = new(TimeProvider.System);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ComposeSessionContentStoreAsync_AnOwnerUnderTheDataDirectory_IsReadAndKeptThere()
    {
        await StoreAFileWithAnOwnerAndALinkAsync();

        var (content, failureMessage) = await ComposeSessionContentStoreAsync("mcp+stdio:", "--directory", "served");

        Assert.IsNull(failureMessage);
        var status = content.GetEntryStatus(content.MapRequestPath("/a.txt"))!;
        Assert.AreEqual((1000u, 100u), (status.OwnerId, status.GroupId));
        Assert.AreEqual(Path.Join(StateFolder, "owners"), content.OwnerRecordsPath);
    }

    [TestMethod]
    public async Task ComposeSessionContentStoreAsync_NoDataDirectory_KeepsTheRecordsInMemory()
    {
        var (content, failureMessage) = await ComposeSessionContentStoreAsync("mcp+stdio:");

        Assert.IsNull(failureMessage);
        Assert.IsNull(content.OwnerRecordsPath);
        Assert.IsNull(content.LinkRecordsPath);
    }

    [TestMethod]
    public async Task ServeAsync_APeerLinkUnderTheDataDirectory_ReadsAndWritesItsTarget()
    {
        await StoreAFileWithAnOwnerAndALinkAsync();

        var (failure, lines, _) = await ServeAsync(
            InitializeLine
            + ToolCallLine(2, "read_file", "{\"path\":\"l\"}")
            + ToolCallLine(3, "write_file", "{\"path\":\"l\",\"text\":\"changed\"}"),
            "--allow-peer-links",
            "--allow-uploads");

        Assert.IsNull(failure);
        Assert.HasCount(3, lines);
        Assert.Contains("original", lines.Single(line => line.Contains("\"id\":2", StringComparison.Ordinal)));
        Assert.AreEqual("changed", await ReadServedFileAsync("a.txt"));
        Assert.AreEqual(ContentEntryKind.None, dataDirectory.GetEntryKind(Path.Join(Path.GetFullPath("served"), "l")));
    }

    [TestMethod]
    [DataRow("owners", ContentStore.MalformedOwnerRecordsReason)]
    [DataRow("links", ContentStore.MalformedLinkRecordsReason)]
    public async Task ServeAsync_MalformedRecords_FailsWithCouldNotReadFileAndServesNothing(string fileName, string reason)
    {
        var path = Path.Join(StateFolder, fileName);
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));
        dataDirectory.CreateDirectory(StateFolder);
        await using (var file = dataDirectory.CreateFileForAsyncWrite(path))
        {
            await file.WriteAsync("not records\n"u8.ToArray(), TestContext.CancellationToken);
        }

        var (failure, lines, log) = await ServeAsync(InitializeLine, "--allow-peer-links");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { $"(37) Could not read {path}: {reason}" }, failure.Lines.ToArray());
        Assert.IsEmpty(lines);
        Assert.AreEqual(string.Empty, log);
    }

    [TestMethod]
    public async Task ServeAsync_CancelledWhileTheRecordsLoad_EndsCleanlyWithoutServing()
    {
        await StoreAFileWithAnOwnerAndALinkAsync();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(InitializeLine));
        using var output = new MemoryStream();
        var log = new StringWriter();

        var failure = await McpStdioComposition.ServeAsync(
            Parse("mcp+stdio:", "--directory", "served"), TimeProvider.System, input, output, log,
            new CancellationToken(canceled: true), dataDirectoryFileSystem: dataDirectory,
            canOpenDataDirectory: _ => true, takeDataDirectoryLock: _ => DataDirectoryLockOutcome.NoLock);

        Assert.IsNull(failure);
        Assert.AreEqual(0L, output.Length);
        Assert.AreEqual(string.Empty, log.ToString());
    }

    private static SurlCommandLine Parse(params string[] arguments) =>
        CommandLineParser.Parse(arguments, ["mcp+stdio"]).CommandLine!;

    private static string ToolCallLine(int id, string name, string arguments) =>
        $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"tools/call\",\"params\":{{\"name\":\"{name}\",\"arguments\":{arguments}}}}}\n";

    private Task<(ContentStore Content, string? FailureMessage)> ComposeSessionContentStoreAsync(params string[] arguments) =>
        McpStdioComposition.ComposeSessionContentStoreAsync(
            Parse(arguments), TimeProvider.System, DiscardingSurlEventPublisher.Instance, dataDirectory, TestContext.CancellationToken);

    // As an earlier surl left the data directory: a file with an owner, and a peer's link to it.
    private async Task StoreAFileWithAnOwnerAndALinkAsync()
    {
        dataDirectory.CreateDirectory(Path.GetFullPath("served"));
        await using (var file = dataDirectory.CreateFileForAsyncWrite(Path.Join(Path.GetFullPath("served"), "a.txt")))
        {
            await file.WriteAsync("original"u8.ToArray(), TestContext.CancellationToken);
        }

        var (content, _) = await ComposeSessionContentStoreAsync("mcp+stdio:", "--allow-peer-links", "--directory", "served");
        Assert.AreEqual(ContentChangeResult.Done, content.SetOwnerForTheTest("/a.txt", 1000, 100));
        Assert.AreEqual(ContentLinkResult.Created, content.CreateLinkForTheTest("/l", "/a.txt"));
    }

    private async Task<(SurlStartFailure? Failure, string[] Lines, string Log)> ServeAsync(string inputText, params string[] options)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(inputText));
        using var output = new MemoryStream();
        var log = new StringWriter();

        var failure = await McpStdioComposition.ServeAsync(
            Parse(["mcp+stdio:", "--directory", "served", .. options]), TimeProvider.System, input, output, log,
            TestContext.CancellationToken, dataDirectoryFileSystem: dataDirectory,
            canOpenDataDirectory: _ => true, takeDataDirectoryLock: _ => DataDirectoryLockOutcome.NoLock);

        return (failure, Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries), log.ToString());
    }

    private async Task<string> ReadServedFileAsync(string name)
    {
        await using var file = dataDirectory.OpenFileForAsyncRead(Path.Join(Path.GetFullPath("served"), name));
        using var reader = new StreamReader(file);
        return await reader.ReadToEndAsync(TestContext.CancellationToken);
    }
}
