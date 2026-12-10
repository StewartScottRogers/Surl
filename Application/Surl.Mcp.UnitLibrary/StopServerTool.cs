using System.Text.Json;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>stop_server</c> tool (ADR-0103 decision 3): stops the server an ID names, releases its ports and
/// forgets it and its exchanges, answering the exit code <c>surl</c> would have exited with. An ID that names no
/// running server is an <c>isError</c> result, and so is a stop that was not clean (serving crashed, or a store could not
/// be saved): its text is the <c>surl</c> line, such as <c>(23) Could not write ...</c> (BL-2529).
/// </summary>
public static class StopServerTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "stop_server";

    /// <summary>The tool's description.</summary>
    internal const string Description = "Stop a Surl server this host started and release its ports.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" }
          },
          "required": ["server_id"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, stopping servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        return new(Name, "Stop a Surl server", Description, InputSchema,
            (arguments, cancellationToken) => StopAsync(servers, arguments, cancellationToken));
    }

    /// <summary>The failure an ID that names no running server is answered with.</summary>
    /// <param name="serverId">The ID given.</param>
    /// <returns>The failure's text.</returns>
    internal static string NoRunningServer(string serverId) => $"no running server has ID {serverId}";

    private static async Task<McpToolResult> StopAsync(RunningSurlServers servers, JsonElement arguments, CancellationToken cancellationToken)
    {
        var serverId = arguments.GetProperty("server_id").GetString()!;
        var stopped = await servers.StopAsync(serverId, cancellationToken);
        if (stopped is null)
        {
            return McpToolResult.FromFailure(NoRunningServer(serverId));
        }

        // The server is stopped and forgotten either way; a failed stop says why (BL-2529).
        return stopped.Failure is { } failure
            ? McpToolResult.FromFailure(failure)
            : ToolResults.FromObject(writer =>
            {
                writer.WriteString("server_id", serverId);
                ToolResults.WriteExitCode(writer, stopped.ExitCode);
            });
    }
}
