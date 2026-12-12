using System.Text.Json;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// Reads one client message against the formats of WAMP's "Messages" ("No Polymorphism": a type code and a number of elements
/// fix the expected types).
/// </summary>
internal static class WampMessageReader
{
    /// <summary>The largest id WAMP allows: 2^53.</summary>
    public const long MaxId = 1L << 53;

    /// <summary>
    /// Reads <paramref name="text"/>.
    /// </summary>
    /// <param name="text">A text message.</param>
    /// <returns>The message, or the problem that makes it a protocol error.</returns>
    public static WampReading Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            return ReadRoot(document.RootElement);
        }
        catch (JsonException)
        {
            return Invalid("The message is not JSON");
        }
    }

    private static WampReading ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
        {
            return Invalid("The message is not a non-empty JSON array");
        }

        var typeCode = 0;
        if (root[0].ValueKind != JsonValueKind.Number || !root[0].TryGetInt32(out typeCode))
        {
            return Invalid("The message type is not an integer");
        }

        var parsed = ReadMessage(typeCode, root);

        return parsed is null ? Invalid($"A {WampMessageTypes.NameOf(typeCode)} message does not have the elements WAMP gives it") : new WampReading(parsed, null);
    }

    private static WampMessage? ReadMessage(int typeCode, JsonElement root) => typeCode switch
    {
        WampMessageTypes.Hello => ReadHello(root),
        WampMessageTypes.Abort => Shaped(root, 3, 5, Kind.Dict, Kind.Text, Kind.List, Kind.Dict) ? new WampAbort() : null,
        WampMessageTypes.Goodbye => Shaped(root, 3, 3, Kind.Dict, Kind.Text) ? new WampGoodbye() : null,
        WampMessageTypes.Subscribe => ReadSubscribe(root),
        WampMessageTypes.Unsubscribe => ReadUnsubscribe(root),
        WampMessageTypes.Publish => ReadPublish(root),
        WampMessageTypes.Call or WampMessageTypes.Register or WampMessageTypes.Unregister => ReadDealerRequest(typeCode, root),
        _ => new WampUnexpected(typeCode),
    };

    private static WampHello? ReadHello(JsonElement root) =>
        Shaped(root, 3, 3, Kind.Text, Kind.Dict) ? new WampHello(root[1].GetString()!) : null;

    private static WampSubscribe? ReadSubscribe(JsonElement root) =>
        Shaped(root, 4, 4, Kind.Id, Kind.Dict, Kind.Text) ? new WampSubscribe(root[1].GetInt64(), root[3].GetString()!) : null;

    private static WampUnsubscribe? ReadUnsubscribe(JsonElement root) =>
        Shaped(root, 3, 3, Kind.Id, Kind.Id) ? new WampUnsubscribe(root[1].GetInt64(), root[2].GetInt64()) : null;

    private static WampPublish? ReadPublish(JsonElement root)
    {
        if (!Shaped(root, 4, 6, Kind.Id, Kind.Dict, Kind.Text, Kind.List, Kind.Dict))
        {
            return null;
        }

        var options = root[2];
        if (options.TryGetProperty("acknowledge", out var acknowledge) && acknowledge.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        return new WampPublish(
            root[1].GetInt64(),
            root[3].GetString()!,
            acknowledge.ValueKind == JsonValueKind.True,
            root.GetArrayLength() > 4 ? root[4].GetRawText() : null,
            root.GetArrayLength() > 5 ? root[5].GetRawText() : null);
    }

    private static WampDealerRequest? ReadDealerRequest(int typeCode, JsonElement root) => typeCode switch
    {
        WampMessageTypes.Unregister => Shaped(root, 3, 3, Kind.Id, Kind.Id) ? new WampDealerRequest(typeCode, root[1].GetInt64(), string.Empty) : null,
        _ => Shaped(root, 4, typeCode == WampMessageTypes.Call ? 6 : 4, Kind.Id, Kind.Dict, Kind.Text, Kind.List, Kind.Dict)
            ? new WampDealerRequest(typeCode, root[1].GetInt64(), root[3].GetString()!)
            : null,
    };

    // True when the array has between minimum and maximum elements and each element after the type has the kind given in order.
    private static bool Shaped(JsonElement root, int minimum, int maximum, params Kind[] kinds)
    {
        var length = root.GetArrayLength();
        if (length < minimum || length > maximum)
        {
            return false;
        }

        for (var index = 1; index < length; index++)
        {
            if (!IsOfKind(root[index], kinds[index - 1]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOfKind(JsonElement element, Kind kind) => kind switch
    {
        Kind.Id => element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var id) && id is >= 1 and <= MaxId,
        Kind.Text => element.ValueKind == JsonValueKind.String,
        Kind.Dict => element.ValueKind == JsonValueKind.Object,
        _ => element.ValueKind == JsonValueKind.Array,
    };

    private static WampReading Invalid(string problem) => new(null, problem);

    private enum Kind
    {
        Id,
        Text,
        Dict,
        List,
    }
}

/// <summary>
/// What reading a client message gave.
/// </summary>
/// <param name="Message">The message, or <see langword="null"/> when it is a protocol error.</param>
/// <param name="Problem">The problem, or <see langword="null"/> when the message was read.</param>
internal sealed record WampReading(WampMessage? Message, string? Problem);
