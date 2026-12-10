using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// The <c>snapshot_server</c> tool (ADR-0124 decisions 3 and 8): takes an in-memory copy of a running server's
/// stores through <c>Surl.Api</c>'s <c>SurlServer.SnapshotAsync</c> and keeps it in the host under an ID, never
/// returning it whole. Result <c>{"snapshot_id"}</c>; the host keeps the newest
/// <see cref="ServerSnapshots.MaxSnapshots"/> per server. A store that refuses, such as one on disk, or stores past
/// 256 MiB, is an <c>isError</c> result. The optional <c>stores</c> (ADR-0195 decisions 2, 7 and 8) copies only the
/// stores named, through <c>SurlServer.SnapshotAsync(stores)</c>; one the server does not hold is an <c>isError</c> result.
/// </summary>
public static class SnapshotServerTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "snapshot_server";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Take a copy of a running Surl server's files, mail, messages, accounts, proxy accounts, TLS-SRP accounts, Redis "
        + "keys, LDAP directory, AMQP 0-9-1 exchanges and bindings, Kafka producer state, MQTT 5 sessions kept with no "
        + "connection and DNS zones, kept in memory by this host, and return its ID for restore_server. It does not copy "
        + "queues exclusive to a connection; Kafka consumer groups; MQTT 5 pending Wills, queued deliveries and "
        + "unacknowledged publishes; open or staged object uploads (S3, Azure Storage, Google Cloud Storage, OCI) or "
        + "Azure Storage's remembered committed block lists; OCI registry tokens; MCP server OAuth state (clients, codes "
        + "and tokens); or MCP HTTP sessions. The newest 4 snapshots per server are kept; the oldest is dropped. With "
        + "`stores`, only the named stores are copied, and restore_server can put back only those; a store the server does "
        + "not hold is refused. content and uploads are named separately.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = $$"""
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            {{StoreArguments.SchemaProperty}}
          },
          "required": ["server_id"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, snapshotting servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Snapshot a Surl server", Description, InputSchema,
            async (running, arguments, cancellationToken) =>
            {
                if (StoreArguments.TryRead(arguments, out var stores) is { } refusal)
                {
                    return McpToolResult.FromFailure(refusal);
                }

                var snapshot = stores is not null
                    ? await running.Server.SnapshotAsync(stores, cancellationToken)
                    : await running.Server.SnapshotAsync(cancellationToken);
                var snapshotId = running.Snapshots.Keep(snapshot);
                return ToolResults.FromObject(writer => writer.WriteString("snapshot_id", snapshotId));
            });
}
