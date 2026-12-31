using System.Text.Json;
using Surl.Api;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>set_file_owner</c> tool (ADR-0241 decision 6): sets the owner and group of a stored file or folder of a
/// running server, through <c>Surl.Api</c>'s <c>SurlServer.Files.SetOwnerAsync</c>. Result
/// <c>{"path", "owner", "group"}</c>; nothing at the path is an <c>isError</c> result <c>no file at &lt;path&gt;</c>,
/// and a path no request may name is an <c>isError</c> result saying why, as for <c>set_file_read_only</c>.
/// </summary>
public static class SetFileOwnerTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "set_file_owner";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Set the owner and group IDs of a stored file or folder of a running Surl server, as the test's own change: "
        + "no client permission is needed. SFTP and FTP listings report them; they are a record only and grant "
        + "nothing. Nothing at the path is an error.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            "path": { "type": "string", "minLength": 1, "description": "The entry's request path, e.g. /reports/a.txt" },
            "owner": { "type": "integer", "minimum": 0, "maximum": 4294967295, "description": "The owner's ID" },
            "group": { "type": "integer", "minimum": 0, "maximum": 4294967295, "description": "The group's ID" }
          },
          "required": ["server_id", "path", "owner", "group"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, setting owners in servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Set the owner of a Surl server's file", Description, InputSchema, SetAsync);

    private static async Task<McpToolResult> SetAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var path = arguments.GetProperty("path").GetString()!;
        var owner = (uint)arguments.GetProperty("owner").GetWholeInt64();
        var group = (uint)arguments.GetProperty("group").GetWholeInt64();
        try
        {
            await running.Server.Files.SetOwnerAsync(path, owner, group);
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
            writer.WriteNumber("owner", owner);
            writer.WriteNumber("group", group);
        });
    }
}
