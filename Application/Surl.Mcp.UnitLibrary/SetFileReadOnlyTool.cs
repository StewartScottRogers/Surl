using System.Text.Json;
using Surl.Api;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>set_file_read_only</c> tool (ADR-0198 decision 6): marks or unmarks a stored file of a running server as
/// read-only, through <c>Surl.Api</c>'s <c>SurlServer.Files.SetReadOnlyAsync</c>. Result <c>{"path", "read_only"}</c>;
/// nothing, a folder or a hidden path at the path is an <c>isError</c> result <c>no file at &lt;path&gt;</c>, and a path
/// no request may name (relative, or holding <c>..</c>) is an <c>isError</c> result saying why, as for <c>delete_file</c>.
/// </summary>
public static class SetFileReadOnlyTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "set_file_read_only";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Mark a stored file of a running Surl server read-only, or make it writable again, as the test's own change: "
        + "no client permission is needed. A client's upload, delete or rename of a read-only file is refused by every "
        + "protocol. Nothing, a folder or a hidden path at the path is an error.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            "path": { "type": "string", "minLength": 1, "description": "The file's request path, e.g. /reports/a.txt" },
            "read_only": { "type": "boolean", "description": "true to mark the file read-only, false to make it writable" }
          },
          "required": ["server_id", "path", "read_only"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, marking files of servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Mark a Surl server's file read-only", Description, InputSchema, SetAsync);

    private static async Task<McpToolResult> SetAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var path = arguments.GetProperty("path").GetString()!;
        var readOnly = arguments.GetProperty("read_only").GetBoolean();
        try
        {
            await running.Server.Files.SetReadOnlyAsync(path, readOnly);
        }
        catch (ArgumentException)
        {
            return McpToolResult.FromFailure(UnnameablePathMessage.For(path));
        }
        catch (SurlSeedRefusedException exception) when (exception.Refusal == "Absent")
        {
            return McpToolResult.FromFailure($"no file at {path}");
        }

        return ToolResults.FromObject(writer =>
        {
            writer.WriteString("path", path);
            writer.WriteBoolean("read_only", readOnly);
        });
    }
}
