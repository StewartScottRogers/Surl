using System.Text.Json;
using Surl.Api;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>create_link</c> tool (ADR-0242 decision 9): makes a peer link in a running server's content store, through
/// <c>Surl.Api</c>'s <c>SurlServer.Files.CreateLinkAsync</c>. Result <c>{"path", "target"}</c>, the target as the store
/// kept it. A link not made, such as while the server was started without <c>--allow-peer-links</c>, is an
/// <c>isError</c> result with the API's message, and a path no request may name is one saying why.
/// </summary>
public static class CreateLinkTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "create_link";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Make a link in a running Surl server's content store, as an SFTP client could: whoever reads or writes the "
        + "link's path reads or writes its target. It is the test's own change, never a link on the host. The server "
        + "must have been started with --allow-peer-links in arguments.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            "path": { "type": "string", "minLength": 1, "description": "Where the link goes, e.g. /reports/latest" },
            "target": { "type": "string", "minLength": 1, "description": "The request path it names, absolute or relative to the link's folder, e.g. /reports/a.txt" }
          },
          "required": ["server_id", "path", "target"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, making links in servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Make a link in a Surl server's content store", Description, InputSchema, CreateLinkAsync);

    private static async Task<McpToolResult> CreateLinkAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var path = arguments.GetProperty("path").GetString()!;
        var target = arguments.GetProperty("target").GetString()!;
        try
        {
            await running.Server.Files.CreateLinkAsync(path, target);
        }
        catch (ArgumentException)
        {
            return McpToolResult.FromFailure(UnnameablePathMessage.For(path));
        }
        catch (SurlSeedRefusedException exception)
        {
            return McpToolResult.FromFailure(exception.Message);
        }

        var kept = await running.Server.Files.ReadLinkAsync(path, cancellationToken);
        return ToolResults.FromObject(writer =>
        {
            writer.WriteString("path", path);
            writer.WriteString("target", kept);
        });
    }
}
