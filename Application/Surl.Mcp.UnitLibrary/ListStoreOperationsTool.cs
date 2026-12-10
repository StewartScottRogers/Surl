using System.Globalization;
using System.Text.Json;
using Surl.Api;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The <c>list_store_operations</c> tool (ADR-0200 decision 5): lists every store a running server holds that has
/// operations, and each operation's name, kind, description and arguments, from <c>Surl.Api</c>'s
/// <c>SurlServer.DescribeStores</c>. The result is the JSON <c>GET /v1/stores</c> answers,
/// <c>{"stores":[{"store","operations":[{"name","kind","description","arguments":[{"name","type","required","description"}]}]}]}</c>,
/// so an agent finds what <c>run_store_operation</c> accepts, including for a store added later.
/// </summary>
public static class ListStoreOperationsTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "list_store_operations";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "List the stores a running Surl server holds and the seed, read and list operations each one offers: each "
        + "operation's name, kind (seed, read or list), description and typed arguments (text, integer, flag or "
        + "bytes as base64). Run one with run_store_operation.";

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

    /// <summary>Creates the tool, listing the stores of servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "List a Surl server's store operations", Description, InputSchema, ListAsync);

    /// <summary>The lower-case name of <paramref name="value"/>, as the JSON writes a kind or a type.</summary>
    /// <param name="value">The enumeration member.</param>
    /// <returns>Its name in lower case.</returns>
    internal static string Lower(Enum value) => value.ToString().ToLower(CultureInfo.InvariantCulture);

    private static Task<McpToolResult> ListAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var stores = running.Server.DescribeStores();
        return Task.FromResult(ToolResults.FromObject(writer =>
        {
            writer.WriteStartArray("stores");
            stores.ToList().ForEach(store => WriteStore(writer, store));
            writer.WriteEndArray();
        }));
    }

    private static void WriteStore(Utf8JsonWriter writer, SurlStoreDescription store)
    {
        writer.WriteStartObject();
        writer.WriteString("store", store.Store.Text);
        writer.WriteStartArray("operations");
        store.Operations.ToList().ForEach(operation => WriteOperation(writer, operation));
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteOperation(Utf8JsonWriter writer, StoreOperation operation)
    {
        writer.WriteStartObject();
        writer.WriteString("name", operation.Name);
        writer.WriteString("kind", Lower(operation.Kind));
        writer.WriteString("description", operation.Description);
        writer.WriteStartArray("arguments");
        operation.Arguments.ToList().ForEach(argument => WriteArgument(writer, argument));
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteArgument(Utf8JsonWriter writer, StoreArgument argument)
    {
        writer.WriteStartObject();
        writer.WriteString("name", argument.Name);
        writer.WriteString("type", Lower(argument.Type));
        writer.WriteBoolean("required", argument.IsRequired);
        writer.WriteString("description", argument.Description);
        writer.WriteEndObject();
    }
}
