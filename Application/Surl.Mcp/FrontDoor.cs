using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Text;

namespace Surl.Mcp;

/// <summary>
/// The front door (compatibility standard, rules 1 to 3; ADR-0258): the small piece an MCP client talks to. It
/// starts the real <c>surl-mcp</c> as a child process and passes the lines through. When the real tool cannot
/// start, does not answer the handshake or ends badly, the front door answers the client itself, saying why. After
/// <see cref="FrontDoorFailureCount.Limit"/> failures in a row it no longer starts the real tool. It never starts
/// it twice in one session.
/// </summary>
internal sealed class FrontDoor
{
    /// <summary>The longest the real tool has to answer the handshake, and to end once its input has ended.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(30);

    // A longer line from the client is passed on in pieces, so the front door never holds more of one than this.
    private const int MaximumClientPieceBytes = 8 * 1024 * 1024;

    private const int MaximumReasonCharacters = 500;

    private readonly IReadOnlyList<string> arguments;

    private readonly FrontDoorSeams seams;

    private readonly TextWriter error;

    private readonly Stream output;

    private readonly FrontDoorLineReader client;

    // Requests passed to the real tool and not yet answered, by id.
    private readonly ConcurrentDictionary<string, FrontDoorMessage> unanswered = new();

    private string lastErrorLine = string.Empty;

    private FrontDoorFailureCount failureCount = null!;

    private FrontDoor(IReadOnlyList<string> arguments, FrontDoorSeams seams, Stream input, Stream output)
    {
        this.arguments = arguments;
        this.seams = seams;
        this.output = output;
        error = seams.GetError();
        client = new FrontDoorLineReader(input, MaximumClientPieceBytes);
    }

    /// <summary>Serves one MCP session through the real tool.</summary>
    /// <param name="arguments">The command-line arguments, passed to the real tool.</param>
    /// <param name="seams">What the front door asks of the process.</param>
    /// <param name="cancellationToken">Cancelled to end the session.</param>
    /// <returns>The real tool's exit code, or 2 when it was never started or did not answer.</returns>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, FrontDoorSeams seams, CancellationToken cancellationToken)
    {
        await using var input = seams.OpenInput();
        await using var output = seams.OpenOutput();
        return await new FrontDoor(arguments, seams, input, output).ServeAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<int> ServeAsync(CancellationToken cancellationToken)
    {
        var first = await ReadClientAsync(cancellationToken).ConfigureAwait(false);
        var handshake = first is null ? null : FrontDoorMessage.Read(first);
        failureCount = FindFailureCount(handshake?.Client ?? string.Empty);
        var (failures, lastReason) = failureCount.Read();
        if (first is not null && failures >= FrontDoorFailureCount.Limit)
        {
            return await ServeOffLineAsync(TurnedOffNotice(failures, lastReason), handshake, cancellationToken).ConfigureAwait(false);
        }

        IRealToolProcess tool;
        try
        {
            tool = seams.StartRealTool(arguments);
        }
        catch (Exception failure) when (failure is Win32Exception or IOException or InvalidOperationException)
        {
            return await FailAsync($"it could not be started: {failure.Message}", handshake, cancellationToken).ConfigureAwait(false);
        }

        using (tool)
        {
            return await ServeThroughAsync(tool, first, handshake, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<int> ServeThroughAsync(
        IRealToolProcess tool, byte[]? first, FrontDoorMessage? handshake, CancellationToken cancellationToken)
    {
        var errorRelay = RelayErrorAsync(tool.Error);
        var toolLines = new FrontDoorLineReader(tool.Output);
        if (first is null)
        {
            CloseInput(tool);
            await RelayToolAsync(toolLines).ConfigureAwait(false);
            return await tool.WaitForExitAsync().ConfigureAwait(false);
        }

        await WriteToolAsync(tool, first, cancellationToken).ConfigureAwait(false);
        if (handshake?.Id is not null && await AnswerHandshakeAsync(toolLines, handshake, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            var reason = await DescribeEndAsync(tool, errorRelay, problem).ConfigureAwait(false);
            return await FailAsync(reason, handshake, cancellationToken).ConfigureAwait(false);
        }

        return await RelayAsync(tool, toolLines, errorRelay, cancellationToken).ConfigureAwait(false);
    }

    // Returns why there is no usable answer, or null once the real tool's answer has reached the client.
    private async Task<string?> AnswerHandshakeAsync(
        FrontDoorLineReader toolLines, FrontDoorMessage handshake, CancellationToken cancellationToken)
    {
        byte[]? response;
        try
        {
            response = await toolLines.ReadAsync(cancellationToken)
                .WaitAsync(TimeLimit, seams.TimeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return $"it did not answer the handshake within {TimeLimit.TotalSeconds:0} seconds";
        }

        if (response is null)
        {
            return "it ended before answering the handshake";
        }

        if (FrontDoorMessage.Read(response)?.Id != handshake.Id)
        {
            return "its answer to the handshake was not the MCP response asked for";
        }

        if (FrontDoorAnswers.FindNewerRevisionNote(handshake.ProtocolVersion) is { } note)
        {
            await error.WriteLineAsync(note).ConfigureAwait(false);
            response = FrontDoorAnswers.AddInstructionsNote(response, note);
        }

        await WriteClientAsync(response).ConfigureAwait(false);
        return null;
    }

    private async Task<int> RelayAsync(
        IRealToolProcess tool, FrontDoorLineReader toolLines, Task errorRelay, CancellationToken cancellationToken)
    {
        using var stopClient = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var fromClient = RelayClientAsync(tool, stopClient.Token);
        var fromTool = RelayToolAsync(toolLines);
        if (await Task.WhenAny(fromClient, fromTool).ConfigureAwait(false) == fromClient)
        {
            return await EndSessionAsync(tool, fromTool, errorRelay).ConfigureAwait(false);
        }

        await stopClient.CancelAsync().ConfigureAwait(false);
        await fromClient.ConfigureAwait(false);
        int exitCode = await EndToolAsync(tool, errorRelay).ConfigureAwait(false);
        if (exitCode == 0)
        {
            failureCount.Clear();
            return exitCode;
        }

        var notice = await RecordFailureAsync(Describe($"it stopped with exit code {exitCode}")).ConfigureAwait(false);
        foreach (var request in unanswered.Values)
        {
            await WriteClientAsync(FrontDoorAnswers.WriteOffLine(request, notice)).ConfigureAwait(false);
        }

        await ServeOffLineAsync(notice, null, cancellationToken).ConfigureAwait(false);
        return exitCode;
    }

    // The client has ended the session: the real tool's input ends and it has TimeLimit to end.
    private async Task<int> EndSessionAsync(IRealToolProcess tool, Task fromTool, Task errorRelay)
    {
        CloseInput(tool);
        await fromTool.WaitAsync(TimeLimit, seams.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        int exitCode = await EndToolAsync(tool, errorRelay).ConfigureAwait(false);
        if (exitCode == 0)
        {
            failureCount.Clear();
        }
        else
        {
            await RecordFailureAsync(Describe($"it ended with exit code {exitCode}")).ConfigureAwait(false);
        }

        return exitCode;
    }

    // Waits TimeLimit for the real tool to end, ends it when it has not, and collects the rest of its standard error.
    private async Task<int> EndToolAsync(IRealToolProcess tool, Task errorRelay)
    {
        var exit = tool.WaitForExitAsync();
        await ((Task)exit.WaitAsync(TimeLimit, seams.TimeProvider)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!exit.IsCompleted)
        {
            tool.Kill();
        }

        int exitCode = await exit.ConfigureAwait(false);
        await errorRelay.WaitAsync(TimeLimit, seams.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return exitCode;
    }

    // The handshake failed: the real tool is ended, and its own last words are added to the reason.
    private async Task<string> DescribeEndAsync(IRealToolProcess tool, Task errorRelay, string problem)
    {
        CloseInput(tool);
        tool.Kill();
        await EndToolAsync(tool, errorRelay).ConfigureAwait(false);
        return Describe(problem);
    }

    private string Describe(string problem) =>
        lastErrorLine.Length == 0 ? problem : $"{problem}: {lastErrorLine}";

    private async Task RelayClientAsync(IRealToolProcess tool, CancellationToken cancellationToken)
    {
        while (await ReadClientAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (FrontDoorMessage.Read(line) is { Id: { } id, Method: not null } request)
            {
                unanswered[id] = request;
            }

            await WriteToolAsync(tool, line, cancellationToken).ConfigureAwait(false);
        }
    }

    // Only whole JSON objects reach the client; anything else the real tool writes goes to standard error.
    private async Task RelayToolAsync(FrontDoorLineReader toolLines)
    {
        while (await toolLines.ReadAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
        {
            if (FrontDoorMessage.Read(line) is not { } message)
            {
                await error.WriteLineAsync($"surl-mcp: dropped a line that is not an MCP message: {Encoding.UTF8.GetString(line).TrimEnd()}")
                    .ConfigureAwait(false);
                continue;
            }

            if (message is { Id: { } id, Method: null })
            {
                unanswered.TryRemove(id, out _);
            }

            await WriteClientAsync(line).ConfigureAwait(false);
        }
    }

    // Passes the real tool's standard error on, keeping the line that best says why it ended: the runtime's
    // "Unhandled exception" line when there is one, otherwise the last line.
    private async Task RelayErrorAsync(Stream toolError)
    {
        using var reader = new StreamReader(toolError, Encoding.UTF8);
        var unhandled = false;
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            await error.WriteLineAsync(line).ConfigureAwait(false);
            if (!unhandled && !string.IsNullOrWhiteSpace(line))
            {
                unhandled = line.StartsWith("Unhandled exception", StringComparison.Ordinal);
                lastErrorLine = line[..Math.Min(line.Length, MaximumReasonCharacters)];
            }
        }
    }

    private async Task<int> FailAsync(string reason, FrontDoorMessage? handshake, CancellationToken cancellationToken)
    {
        var notice = await RecordFailureAsync(reason).ConfigureAwait(false);
        return await ServeOffLineAsync(notice, handshake, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> RecordFailureAsync(string reason)
    {
        var oneLine = reason.ReplaceLineEndings(" ");
        failureCount.Add(oneLine);
        var notice = $"surl-mcp is off line: {oneLine}. {WhatToDo()}";
        await error.WriteLineAsync(notice).ConfigureAwait(false);
        return notice;
    }

    private string TurnedOffNotice(int failures, string lastReason)
    {
        var notice = $"surl-mcp is off because it failed {failures} times in a row and was not started: {lastReason}. "
            + $"It starts again when surl-mcp, your MCP client or its options change, or when you reset it by deleting {failureCount.FilePath}. "
            + WhatToDo();
        error.WriteLine(notice);
        return notice;
    }

    private string WhatToDo() =>
        "Your MCP client works as normal. Update surl-mcp with \"dotnet tool update --global Surly.Surl.Mcp\", or from "
        + "https://github.com/StewartScottRogers/Surl/releases; turn it off by removing it from your MCP client's servers, "
        + $"or turn off all our tools by creating the file {CreateToolsOffSwitch().FilePath}.";

    // Answers the handshake already read, then every request until the client ends the session.
    private async Task<int> ServeOffLineAsync(string notice, FrontDoorMessage? message, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (message is { Id: not null, Method: not null })
            {
                await WriteClientAsync(FrontDoorAnswers.WriteOffLine(message, notice)).ConfigureAwait(false);
            }

            if (await ReadClientAsync(cancellationToken).ConfigureAwait(false) is not { } line)
            {
                return (int)Surl.Protocol.Abstractions.SurlExitCode.FailedInit;
            }

            message = FrontDoorMessage.Read(line);
        }
    }

    private ToolsOffSwitch CreateToolsOffSwitch() =>
        new(
            seams.ReadEnvironmentVariable(ToolsOffSwitch.LocalAppDataEnvironmentVariable),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            File.Exists);

    private FrontDoorFailureCount FindFailureCount(string clientName) =>
        FrontDoorFailureCount.Find(
            Path.GetDirectoryName(CreateToolsOffSwitch().FilePath)!,
            typeof(FrontDoor).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
            clientName,
            [seams.ReadEnvironmentVariable(SurlMcpCommandLine.RootEnvironmentVariable) ?? string.Empty, .. arguments]);

    // A cancelled session reads as one the client ended.
    private async Task<byte[]?> ReadClientAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await client.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    // Ending the input of a real tool that has already gone may fail; there is nothing left to end.
    private static void CloseInput(IRealToolProcess tool)
    {
        try
        {
            tool.Input.Dispose();
        }
        catch (IOException)
        {
        }
    }

    // A real tool that has ended takes no more input; its end is seen on its output.
    private static async Task WriteToolAsync(IRealToolProcess tool, byte[] line, CancellationToken cancellationToken)
    {
        try
        {
            await tool.Input.WriteAsync(line, cancellationToken).ConfigureAwait(false);
            await tool.Input.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
        }
    }

    // A client that has gone takes no more output; its end is seen on the input.
    private async Task WriteClientAsync(byte[] line)
    {
        try
        {
            await output.WriteAsync(line).ConfigureAwait(false);
            await output.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
        }
    }
}
