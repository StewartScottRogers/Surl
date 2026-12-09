using System.Text.Json;
using Surl.Api;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The <c>run_store_operation</c> tool (ADR-0200 decision 5): runs one seed, read or list operation of one store a
/// running server holds, by name, through <c>Surl.Api</c>'s <c>SurlServer.RunStoreOperationAsync</c>. The result is
/// the JSON the control route answers, <c>{"store","operation","kind","result":{...}}</c>. An unknown store, an
/// unknown operation, an argument that is unknown, missing or of the wrong type, or a store's own refusal is an
/// <c>isError</c> result with the reason, and changes nothing.
/// </summary>
public static class RunStoreOperationTool
{
    /// <summary>The tool's name.</summary>
    public const string Name = "run_store_operation";

    /// <summary>The tool's description.</summary>
    internal const string Description =
        "Run one operation of one store of a running Surl server by name, e.g. store mail, operation deliver. "
        + "list_store_operations names the stores, their operations and each operation's arguments. Give the "
        + "arguments as an object: text as a string, integer as a whole number, flag as true or false, bytes as a "
        + "base64 string.";

    /// <summary>The tool's input schema.</summary>
    internal const string InputSchema = """
        {
          "type": "object",
          "properties": {
            "server_id": { "type": "string", "description": "The ID start_server returned, e.g. s1" },
            "store": { "type": "string", "minLength": 1, "description": "The store's name, e.g. mail" },
            "operation": { "type": "string", "minLength": 1, "description": "The operation's name, e.g. deliver" },
            "arguments": { "type": "object", "description": "The operation's arguments by name; omit for none" }
          },
          "required": ["server_id", "store", "operation"],
          "additionalProperties": false
        }
        """;

    /// <summary>Creates the tool, running operations on servers in <paramref name="servers"/>.</summary>
    /// <param name="servers">The host's running servers.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="servers"/> is <see langword="null"/>.</exception>
    public static McpTool Create(RunningSurlServers servers) =>
        RunningServerTool.Create(servers, Name, "Run a Surl server's store operation", Description, InputSchema, RunAsync);

    private static async Task<McpToolResult> RunAsync(RunningSurlServer running, JsonElement arguments, CancellationToken cancellationToken)
    {
        var storeText = arguments.GetProperty("store").GetString()!;
        var operationName = arguments.GetProperty("operation").GetString()!;
        var description = StoreName.TryCreate(storeText, out var store)
            ? running.Server.DescribeStores().FirstOrDefault(candidate => candidate.Store == store)
            : null;
        if (description is null)
        {
            return McpToolResult.FromFailure($"no store named '{storeText}' has operations");
        }

        if (description.Operations.FirstOrDefault(candidate => candidate.Name == operationName) is not { } operation)
        {
            return McpToolResult.FromFailure($"the store '{storeText}' has no operation '{operationName}'");
        }

        try
        {
            var values = ReadValues(operation, arguments);
            var result = await running.Server.RunStoreOperationAsync(description.Store, operationName, values, cancellationToken);
            return ToolResults.FromObject(writer =>
            {
                writer.WriteString("store", result.Store.Text);
                writer.WriteString("operation", result.Operation);
                writer.WriteString("kind", ListStoreOperationsTool.Lower(result.Kind));
                writer.WritePropertyName("result");
                result.Json.WriteTo(writer);
            });
        }
        catch (ArgumentException refused)
        {
            return McpToolResult.FromFailure(refused.Message);
        }
    }

    private static Dictionary<string, StoreArgumentValue> ReadValues(StoreOperation operation, JsonElement arguments)
    {
        var values = new Dictionary<string, StoreArgumentValue>(StringComparer.Ordinal);
        if (arguments.TryGetProperty("arguments", out var given))
        {
            given.EnumerateObject().ToList().ForEach(member => values[member.Name] = ReadValue(operation, member));
        }

        return values;
    }

    private static StoreArgumentValue ReadValue(StoreOperation operation, JsonProperty member)
    {
        var argument = operation.Arguments.FirstOrDefault(candidate => candidate.Name == member.Name)
            ?? throw new StoreArgumentException($"unknown argument '{member.Name}'");

        return TryRead(argument.Type, member.Value) ?? throw new StoreArgumentException($"argument '{argument.Name}' must be {Describe(argument.Type)}");
    }

    private static StoreArgumentValue? TryRead(StoreArgumentType type, JsonElement value) => (type, value.ValueKind) switch
    {
        (StoreArgumentType.Text, JsonValueKind.String) => StoreArgumentValue.Text(value.GetString()!),
        (StoreArgumentType.Integer, JsonValueKind.Number) when value.TryGetInt64(out var number) => StoreArgumentValue.Integer(number),
        (StoreArgumentType.Flag, JsonValueKind.True) => StoreArgumentValue.Flag(true),
        (StoreArgumentType.Flag, JsonValueKind.False) => StoreArgumentValue.Flag(false),
        (StoreArgumentType.Bytes, JsonValueKind.String) when value.TryGetBytesFromBase64(out var bytes) => StoreArgumentValue.Bytes(bytes),
        _ => null,
    };

    private static string Describe(StoreArgumentType type) => type switch
    {
        StoreArgumentType.Text => "a string",
        StoreArgumentType.Integer => "a whole number",
        StoreArgumentType.Flag => "true or false",
        _ => "a base64 string",
    };
}
