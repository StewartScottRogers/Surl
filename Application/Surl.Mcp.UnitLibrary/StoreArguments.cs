using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The optional <c>stores</c> argument <c>reset_server</c>, <c>snapshot_server</c> and <c>restore_server</c> share
/// (ADR-0195 decisions 2, 7 and 8; ADR-0200 decision 2): its input schema text and its reader. A store is named by
/// any valid store name, so a store of a test's own is named as a built-in one is.
/// </summary>
internal static class StoreArguments
{
    /// <summary>The <c>stores</c> property of an input schema, in the spelling of <c>get_events</c>' <c>store</c>.</summary>
    internal const string SchemaProperty = """
        "stores": { "type": "array", "minItems": 1,
          "items": { "type": "string", "minLength": 1 },
          "description": "Only these stores, each a lower-case name of letters, digits and single underscores that the server holds, e.g. content, mail, bus, accounts, keyspace, directory, zones, exchanges, sessions, producers, uploads, proxy_accounts, tls_srp_accounts, memcached, or a store of the test's own such as calendar; every other store is left as it is. Absent means every store the server holds (restore_server: every store the snapshot holds). Mail follows the accounts when exactly one of mail and accounts is named. content and uploads are named separately." }
        """;

    /// <summary>The refusal of a name that is not a valid store name.</summary>
    /// <param name="argumentName">The argument that held it.</param>
    /// <returns>The refusal's text.</returns>
    internal static string InvalidNameMessage(string argumentName) =>
        $"{argumentName} must be a lower-case name of letters, digits and single underscores";

    /// <summary>The refusal of a store the server does not hold.</summary>
    /// <param name="store">The store named.</param>
    /// <returns>The refusal's text.</returns>
    internal static string NotHeldMessage(StoreName store) => $"the server holds no store named '{store.Text}'";

    /// <summary>Reads <c>stores</c>.</summary>
    /// <param name="arguments">The tool's arguments, which the input schema has already checked.</param>
    /// <param name="stores">The stores named, or <see langword="null"/> when the argument is absent.</param>
    /// <returns><see langword="null"/>, or why a name is refused.</returns>
    internal static string? TryRead(JsonElement arguments, out IReadOnlyCollection<StoreName>? stores)
    {
        stores = null;
        if (!arguments.TryGetProperty("stores", out var given))
        {
            return null;
        }

        var names = new List<StoreName>();
        foreach (var item in given.EnumerateArray())
        {
            if (!StoreName.TryCreate(item.GetString(), out var name))
            {
                return InvalidNameMessage("stores");
            }

            names.Add(name);
        }

        stores = names;
        return null;
    }
}
