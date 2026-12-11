using System.Text.Json;

namespace Surl.Otlp;

/// <summary>Reads <c>KeyValue</c> and <c>AnyValue</c> objects in OTLP's JSON mapping, nested to <see cref="OtlpValue.MaximumNesting" />.</summary>
internal static class JsonAnyValues
{
    public static void ReadAttributes(JsonElement array, List<OtlpAttribute> into)
    {
        foreach (var element in JsonValues.Items(array))
        {
            into.Add(ReadKeyValue(element, 1));
        }
    }

    public static OtlpAttribute ReadKeyValue(JsonElement element, int depth)
    {
        JsonValues.RequireKind(element, JsonValueKind.Object);
        var key = string.Empty;
        var value = OtlpValue.None;
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (property.Name == "key")
            {
                key = JsonValues.ReadString(property.Value);
            }
            else if (property.Name == "value")
            {
                value = ReadAnyValue(property.Value, depth);
            }
        }

        return new OtlpAttribute(key, value);
    }

    public static OtlpValue ReadAnyValue(JsonElement element, int depth)
    {
        if (depth > OtlpValue.MaximumNesting)
        {
            throw new OtlpMalformedException(OtlpMalformed.NestingTooDeep);
        }

        JsonValues.RequireKind(element, JsonValueKind.Object);
        var value = OtlpValue.None;
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Null)
            {
                value = ReadMember(JsonNames.ToCamel(property.Name), property.Value, depth) ?? value;
            }
        }

        return value;
    }

    private static readonly Dictionary<string, Func<JsonElement, int, OtlpValue>> Members = new()
    {
        ["stringValue"] = (member, _) => OtlpValue.Scalar("string", JsonValues.ReadString(member)),
        ["boolValue"] = (member, _) => OtlpValue.Scalar("bool", JsonValues.ReadBoolText(member)),
        ["intValue"] = (member, _) => OtlpValue.Scalar("int", JsonValues.ReadInt64Text(member)),
        ["doubleValue"] = (member, _) => OtlpValue.Scalar("double", JsonValues.ReadDoubleText(member)),
        ["arrayValue"] = (member, depth) => OtlpValue.Array(ReadValues(member, depth, (item, next) => ReadAnyValue(item, next))),
        ["kvlistValue"] = (member, depth) => OtlpValue.KeyValueList(ReadValues(member, depth, (item, next) => ReadKeyValue(item, next))),
        ["bytesValue"] = (member, _) => OtlpValue.Scalar("bytes", JsonValues.ReadBase64Text(member)),
    };

    private static OtlpValue? ReadMember(string name, JsonElement member, int depth) =>
        Members.TryGetValue(name, out var read) ? read(member, depth) : null;
    private static List<T> ReadValues<T>(JsonElement container, int depth, Func<JsonElement, int, T> readItem)
    {
        JsonValues.RequireKind(container, JsonValueKind.Object);
        var items = new List<T>();
        foreach (var property in container.EnumerateObject())
        {
            if (property.Name == "values" && property.Value.ValueKind != JsonValueKind.Null)
            {
                items.AddRange(JsonValues.Items(property.Value).Select(item => readItem(item, depth + 1)));
            }
        }

        return items;
    }
}

