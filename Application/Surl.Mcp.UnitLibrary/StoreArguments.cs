using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The optional <c>stores</c> argument <c>reset_server</c>, <c>snapshot_server</c> and <c>restore_server</c> share
/// (ADR-0195 decisions 2, 7 and 8): its input schema text and its reader.
/// </summary>
internal static class StoreArguments
{
    /// <summary>The <c>stores</c> property of an input schema, in the spelling of <c>get_events</c>' <c>store</c>.</summary>
    internal const string SchemaProperty = """
        "stores": { "type": "array", "minItems": 1,
          "items": { "type": "string", "enum": ["content", "mail", "bus", "accounts", "keyspace", "directory", "zones", "exchanges", "sessions", "producers", "uploads", "proxy_accounts", "tls_srp_accounts"] },
          "description": "Only these stores; every other store is left as it is. Absent means every store the server holds (restore_server: every store the snapshot holds). Mail follows the accounts when exactly one of mail and accounts is named. content and uploads are named separately." }
        """;

    /// <summary>Reads <c>stores</c>.</summary>
    /// <param name="arguments">The tool's arguments, which the input schema has already checked.</param>
    /// <returns>The stores named, or <see langword="null"/> when the argument is absent.</returns>
    internal static IReadOnlyCollection<StoreKind>? Read(JsonElement arguments) =>
        arguments.TryGetProperty("stores", out var stores)
            ? [.. stores.EnumerateArray().Select(store => ReadStore(store.GetString()!))]
            : null;

    private static StoreKind ReadStore(string name) =>
        Enum.GetValues<StoreKind>().Single(kind => JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString()) == name);
}
