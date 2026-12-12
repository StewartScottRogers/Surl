using System.Text.Json;

namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// Reads one client message against the formats <c>PROTOCOL.md</c> gives <c>subscribe</c> and <c>complete</c>; any other message
/// needs only a string <c>type</c>.
/// </summary>
internal static class GraphqlTransportWsMessageReader
{
    /// <summary>
    /// Reads <paramref name="text"/>.
    /// </summary>
    /// <param name="text">A text message.</param>
    /// <returns>The message, or the problem that makes it invalid.</returns>
    public static GraphqlTransportWsReading Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return ReadRoot(document.RootElement);
        }
        catch (JsonException)
        {
            return Invalid("Invalid message: it is not JSON");
        }
    }

    private static GraphqlTransportWsReading ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Invalid("Invalid message: it is not a JSON object");
        }

        if (StringOf(root, "type") is not { } type)
        {
            return Invalid("Invalid message: it has no string type");
        }

        var id = StringOf(root, "id");

        return type switch
        {
            "subscribe" => ReadSubscribe(id, root),
            "complete" when id is null => Invalid("Invalid message: a complete message needs an id"),
            _ => Valid(new GraphqlTransportWsMessage(type, id, null)),
        };
    }

    private static GraphqlTransportWsReading ReadSubscribe(string? id, JsonElement root)
    {
        if (id is null)
        {
            return Invalid("Invalid message: a subscribe message needs an id");
        }

        if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object || StringOf(payload, "query") is not { } query)
        {
            return Invalid("Invalid message: a subscribe message needs a payload with a query");
        }

        return TryReadOperationName(payload, out var operationName)
            ? Valid(new GraphqlTransportWsMessage("subscribe", id, new GraphqlTransportWsOperation(query, operationName)))
            : Invalid("Invalid message: operationName must be a string or null");
    }

    private static bool TryReadOperationName(JsonElement payload, out string? operationName)
    {
        operationName = null;
        if (!payload.TryGetProperty("operationName", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        operationName = StringOf(payload, "operationName");

        return operationName is not null;
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static GraphqlTransportWsReading Valid(GraphqlTransportWsMessage message) => new(message, null);

    private static GraphqlTransportWsReading Invalid(string problem) => new(null, problem);
}
