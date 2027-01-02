using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

[TestClass]
public sealed class FrontDoorTests
{
    private const string Reply = """{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-06-18","instructions":"Real."}}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RunAsync_HealthyTool_PassesLinesBothWaysAndExitsWithItsCode()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine(Initialize());
        Assert.AreEqual(Initialize() + "\n", await door.Tool.NextInputAsync());
        door.Tool.Write(Reply);
        Assert.AreEqual(Reply + "\n", await door.Output.NextWriteAsync());
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":9,"result":{}}""");
        await door.Tool.NextInputAsync();
        door.Client.WriteLine("not JSON");
        await door.Tool.NextInputAsync();
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":2,"method":"ping"}""");
        await door.Tool.NextInputAsync();
        door.Tool.Write("""{"jsonrpc":"2.0","id":2,"result":{}}""");
        await door.Output.NextWriteAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);

        Assert.AreEqual(0, await door.Session);
        Assert.IsFalse(door.Tool.Killed);
        Assert.IsEmpty(door.CountFiles());
        Assert.AreEqual(string.Empty, door.ErrorText);
    }

    [TestMethod]
    public async Task RunAsync_ToolCannotStart_AnswersTheHandshakeWithTheReasonAndWhatToDo()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken)
        {
            StartFailure = new Win32Exception("Access is denied."),
        };
        door.Start();

        door.Client.WriteLine(Initialize());
        var notice = Instructions(await door.Output.NextWriteAsync());
        door.Client.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        door.Client.WriteLine("not JSON");
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var list = await door.Output.NextWriteAsync();
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":"a","method":"tools/call","params":{"name":"start_server"}}""");
        var call = await door.Output.NextWriteAsync();
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":3,"method":"ping"}""");
        var ping = await door.Output.NextWriteAsync();
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":4,"method":"resources/list"}""");
        var other = await door.Output.NextWriteAsync();
        door.Client.Complete();

        Assert.AreEqual((int)SurlExitCode.FailedInit, await door.Session);
        StringAssert.StartsWith(notice, "surl-mcp is off line: it could not be started: ");
        StringAssert.Contains(notice, "Access is denied.");
        StringAssert.Contains(notice, "Your MCP client works as normal.");
        StringAssert.Contains(notice, "dotnet tool update --global Surly.Surl.Mcp");
        StringAssert.Contains(notice, "tools-off");
        StringAssert.Contains(door.ErrorText, notice);
        Assert.AreEqual(0, Result(list).GetProperty("tools").GetArrayLength());
        Assert.IsTrue(Result(call).GetProperty("isError").GetBoolean());
        Assert.AreEqual(notice, Result(call).GetProperty("content")[0].GetProperty("text").GetString());
        StringAssert.Contains(call, "\"id\":\"a\"");
        Assert.AreEqual(0, Result(ping).EnumerateObject().Count());
        Assert.AreEqual(notice, Parse(other).GetProperty("error").GetProperty("message").GetString());
    }

    [TestMethod]
    public async Task RunAsync_ToolCrashesBeforeAnswering_NamesTheUnhandledException()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine(Initialize());
        await door.Tool.NextInputAsync();
        door.Tool.WriteError("Unhandled exception. System.InvalidOperationException: boom\n   at Surl.Mcp.Program.Main()\n");
        door.Tool.End(134);
        var notice = Instructions(await door.Output.NextWriteAsync());
        door.Client.Complete();

        await door.Session;
        StringAssert.Contains(notice, "it ended before answering the handshake: Unhandled exception. System.InvalidOperationException: boom.");
        Assert.HasCount(1, door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_ToolAnswersGarbage_EndsItAndAnswersForIt()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine(Initialize());
        await door.Tool.NextInputAsync();
        door.Tool.Write("Hello!");
        var notice = Instructions(await door.Output.NextWriteAsync());
        door.Client.Complete();

        await door.Session;
        Assert.IsTrue(door.Tool.Killed);
        StringAssert.Contains(notice, "its answer to the handshake was not the MCP response asked for");
    }

    [TestMethod]
    public async Task RunAsync_ToolHangsOnTheHandshake_EndsItAfterTheTimeLimit()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine(Initialize());
        await door.Tool.NextInputAsync();
        await door.Time.AdvanceWhenWaitedOnAsync(FrontDoor.TimeLimit);
        var notice = Instructions(await door.Output.NextWriteAsync());
        door.Client.Complete();

        await door.Session;
        Assert.IsTrue(door.Tool.Killed);
        StringAssert.Contains(notice, "it did not answer the handshake within 30 seconds");
    }

    [TestMethod]
    public async Task RunAsync_ToolCrashesAfterTheHandshake_AnswersTheUnansweredCallAndLaterRequests()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);

        door.Client.WriteLine("""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"start_server"}}""");
        await door.Tool.NextInputAsync();
        door.Tool.WriteError("last words\n\n");
        door.Tool.End(1);
        var pending = await door.Output.NextWriteAsync();
        door.Client.WriteLine("""{"jsonrpc":"2.0","id":8,"method":"tools/list"}""");
        var list = await door.Output.NextWriteAsync();
        door.Client.Complete();

        Assert.AreEqual(1, await door.Session);
        StringAssert.Contains(pending, "\"id\":7");
        StringAssert.Contains(
            Result(pending).GetProperty("content")[0].GetProperty("text").GetString(),
            "surl-mcp is off line: it stopped with exit code 1: last words.");
        Assert.AreEqual(0, Result(list).GetProperty("tools").GetArrayLength());
        Assert.HasCount(1, door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_ToolWritesALineThatIsNotAMessage_DropsItToStandardError()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);

        door.Tool.Write("stray text");
        door.Tool.Write("[1]");
        door.Tool.Write("""{"jsonrpc":"2.0","method":"notifications/message"}""");
        var passed = await door.Output.NextWriteAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);
        await door.Session;

        StringAssert.Contains(passed, "notifications/message");
        StringAssert.Contains(door.ErrorText, "surl-mcp: dropped a line that is not an MCP message: stray text");
        Assert.HasCount(2, door.Output.Writes);
    }

    [TestMethod]
    public async Task RunAsync_ToolDoesNotEndAfterTheClient_EndsItAndCountsTheFailure()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);

        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        await door.Time.AdvanceWhenWaitedOnAsync(FrontDoor.TimeLimit);
        await door.Time.AdvanceWhenWaitedOnAsync(FrontDoor.TimeLimit);

        Assert.AreEqual(UnitTestRealToolProcess.KilledExitCode, await door.Session);
        Assert.IsTrue(door.Tool.Killed);
        Assert.HasCount(1, door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_ThreeFailures_DoesNotStartTheToolAndSaysHowToReset()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken) { StartFailure = new IOException("no such file") };
        for (int attempt = 0; attempt < FrontDoorFailureCount.Limit; attempt++)
        {
            await door.RunOneHandshakeAsync(Initialize());
        }

        var notice = await door.RunOneHandshakeAsync(Initialize());

        Assert.AreEqual(3, door.Starts);
        var countFile = Assert.ContainsSingle(door.CountFiles());
        StringAssert.StartsWith(notice, "surl-mcp is off because it failed 3 times in a row and was not started: it could not be started: no such file.");
        StringAssert.Contains(notice, $"by deleting {countFile}.");
        StringAssert.Contains(door.ErrorText, notice);

        File.Delete(countFile);
        await door.RunOneHandshakeAsync(Initialize());
        Assert.AreEqual(4, door.Starts);
    }

    [TestMethod]
    [DataRow("2.0", "client", null)]
    [DataRow("1.0", "other", null)]
    [DataRow("1.0", "client", "--log-level")]
    public async Task RunAsync_ThreeFailuresThenTheClientOrItsOptionsChange_StartsTheToolAgain(
        string clientVersion, string clientName, string? option)
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken) { StartFailure = new InvalidOperationException("no") };
        for (int attempt = 0; attempt < FrontDoorFailureCount.Limit; attempt++)
        {
            await door.RunOneHandshakeAsync(Initialize());
        }

        door.Arguments = option is null ? [] : [option, "error"];
        await door.RunOneHandshakeAsync(Initialize(client: clientName, clientVersion: clientVersion));

        Assert.AreEqual(4, door.Starts);
    }

    [TestMethod]
    public async Task RunAsync_ASessionThatEndsWellAfterFailures_StartsANewCount()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken) { StartFailure = new IOException("no") };
        await door.RunOneHandshakeAsync(Initialize());
        await door.RunOneHandshakeAsync(Initialize());
        door.StartFailure = null;

        door.Renew();
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);
        await door.Session;

        Assert.IsEmpty(door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_NewerProtocolRevision_WorksWithANoteInTheInstructionsAndOnStandardError()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine(Initialize(protocolVersion: "2031-01-01"));
        await door.Tool.NextInputAsync();
        door.Tool.Write(Reply);
        var response = await door.Output.NextWriteAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);
        await door.Session;

        var instructions = Instructions(response);
        StringAssert.StartsWith(instructions, "Real. surl-mcp: your MCP client asked for protocol revision 2031-01-01, newer than surl-mcp knows");
        StringAssert.Contains(instructions, "answers 2025-06-18");
        StringAssert.Contains(door.ErrorText, "2031-01-01");
    }

    [TestMethod]
    public async Task RunAsync_NewerProtocolRevisionRefusedByTheTool_PassesTheErrorUnchanged()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();
        const string Refusal = """{"jsonrpc":"2.0","id":1,"error":{"code":-32602,"message":"bad"}}""";

        door.Client.WriteLine(Initialize(protocolVersion: "2031-01-01"));
        await door.Tool.NextInputAsync();
        door.Tool.Write(Refusal);
        var response = await door.Output.NextWriteAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);
        await door.Session;

        Assert.AreEqual(Refusal + "\n", response);
    }

    [TestMethod]
    public async Task RunAsync_FirstMessageIsANotification_RelaysWithoutWaitingForAnAnswer()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        await door.Tool.NextInputAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);

        Assert.AreEqual(0, await door.Session);
    }

    [TestMethod]
    public async Task RunAsync_FirstLineIsNotAMessage_PassesItToTheTool()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();

        door.Client.WriteLine("not JSON");
        var passed = await door.Tool.NextInputAsync();
        door.Client.Complete();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);

        Assert.AreEqual("not JSON\n", passed);
        Assert.AreEqual(0, await door.Session);
    }

    [TestMethod]
    public async Task StartAsync_Help_RunsInProcessEvenForAnMcpClient()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);

        var exitCode = await Program.StartAsync(["--help"], door.CreateSeams());

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(0, door.Starts);
        Assert.AreEqual(SurlMcpHelpText.Help, Assert.ContainsSingle(door.Output.Writes));
    }

    [TestMethod]
    public async Task Main_Version_AnswersWithoutAFrontDoor()
    {
        Assert.AreEqual(0, await Program.Main(["--version"]));
    }

    [TestMethod]
    public async Task RunAsync_NoInputAtAll_EndsTheToolsInputAndReturnsItsExitCodeWithoutCounting()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Client.Complete();
        door.Start();

        await door.Tool.InputEnded.Task;
        door.Tool.End(2);

        Assert.AreEqual(2, await door.Session);
        Assert.IsEmpty(door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_ToolEndsWellWhileTheClientIsStillThere_ReturnsZero()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken);
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);

        door.Tool.End(0);

        Assert.AreEqual(0, await door.Session);
        Assert.IsEmpty(door.CountFiles());
    }

    [TestMethod]
    public async Task RunAsync_Cancelled_EndsTheToolsInput()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var door = new UnitTestFrontDoor(stop.Token);
        door.Start();
        await door.HandshakeAsync(Initialize(), Reply);

        await stop.CancelAsync();
        await door.Tool.InputEnded.Task;
        door.Tool.End(0);

        Assert.AreEqual(0, await door.Session);
    }

    [TestMethod]
    public async Task RunAsync_ClientGoneAndToolInputBroken_StillEndsCleanly()
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken, writesBeforeFailure: 0);
        door.Tool.BreakInput();
        door.Start();

        door.Client.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        door.Client.Complete();
        door.Tool.Write(Reply);
        door.Tool.End(0);

        Assert.AreEqual(0, await door.Session);
    }

    [TestMethod]
    public void AddInstructionsNote_ResultWithoutInstructions_SetsTheNote()
    {
        var response = FrontDoorAnswers.AddInstructionsNote("""{"id":1,"result":{}}"""u8.ToArray(), "Note.");

        Assert.AreEqual("Note.", Instructions(Encoding.UTF8.GetString(response)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("2025-06-18")]
    [DataRow("2024-11-05")]
    public void FindNewerRevisionNote_NotNewer_IsNull(string? requested)
    {
        Assert.IsNull(FrontDoorAnswers.FindNewerRevisionNote(requested));
    }

    [TestMethod]
    public void WriteOffLine_InitializeWithoutARevision_AnswersTheLatest()
    {
        var response = FrontDoorAnswers.WriteOffLine(new FrontDoorMessage("1", "initialize", null, string.Empty), "off");

        Assert.AreEqual("2025-06-18", Result(Encoding.UTF8.GetString(response)).GetProperty("protocolVersion").GetString());
    }

    [TestMethod]
    public async Task ProcessSeams_ReadTheProcess()
    {
        var seams = FrontDoorSeams.Process;

        Assert.AreEqual(System.Console.IsInputRedirected, seams.IsInputRedirected());
        Assert.AreSame(System.Console.Error, seams.GetError());
        Assert.AreSame(TimeProvider.System, seams.TimeProvider);
        await using var output = seams.OpenOutput();
        Assert.IsTrue(output.CanWrite);
    }

    [TestMethod]
    [DataRow(true, null, true, DisplayName = "An MCP client asking for a session")]
    [DataRow(false, null, false, DisplayName = "A terminal")]
    [DataRow(true, "1", false, DisplayName = "The real tool itself")]
    public async Task StartAsync_UsesTheFrontDoorOnlyForAnMcpClient(bool redirected, string? marker, bool frontDoor)
    {
        using var door = new UnitTestFrontDoor(TestContext.CancellationToken) { StartFailure = new IOException("no") };
        door.Environment[RealToolProcess.BehindFrontDoorEnvironmentVariable] = marker;
        door.Client.Complete();

        await Program.StartAsync(["--bogus"], door.CreateSeams() with { IsInputRedirected = () => redirected });

        Assert.AreEqual(frontDoor ? 1 : 0, door.Starts);
        Assert.AreEqual(frontDoor, door.ErrorText.StartsWith("surl-mcp is off line", StringComparison.Ordinal));
    }

    private static string Initialize(string protocolVersion = "2025-06-18", string client = "client", string clientVersion = "1.0") =>
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"REVISION","capabilities":{},"clientInfo":{"name":"NAME","version":"VERSION"}}}"""
            .Replace("REVISION", protocolVersion).Replace("NAME", client).Replace("VERSION", clientVersion);

    private static JsonElement Parse(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.Clone();
    }

    private static JsonElement Result(string line) => Parse(line).GetProperty("result");

    private static string Instructions(string line) => Result(line).GetProperty("instructions").GetString()!;
}
