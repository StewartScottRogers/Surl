using System.Text.Json;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>read_link</c> tool (ADR-0242 decision 9): reads the target of a peer link in a running server's content
/// store, through <c>Surl.Api</c>'s <c>SurlServer.Files.ReadLinkAsync</c>. Result <c>{"path", "target"}</c>. It
/// publishes no event; no link there or a path no request may name is an <c>isError</c> result with the API's message.
/// </summary>
public static class ReadLinkTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "read_link";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Read where a link in a running Surl server's content store points, one an SFTP client or create_link made: "
        + "the absolute request path of its target, which may not exist. No link at the path is an error.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            "path": { "type": "string", "minLength": 1, "description": "The link's request path, e.g. /reports/latest" }
          },
          "required": ["server_id", "path"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, reading from servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Read a link in a Surl server's content store", Description, InputSchema, ReadLinkAsync);

    private static async Task<McpToolResult> ReadLinkAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var path = arguments.GetProperty("path").GetString()!;
        var target = await running.Server.Files.ReadLinkAsync(path, cancellationToken);
        return ToolResults.FromObject(writer =>
        {
            writer.WriteString("path", path);
            writer.WriteString("target", target);
        });
    }
}
