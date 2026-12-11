using System.Text.Json;

namespace Surl.Otlp;

internal delegate void JsonSetter<T>(T target, JsonElement value);

/// <summary>A message type as a table from camelCase field name to the code that stores it; unknown and <c>null</c> members are skipped.</summary>
internal sealed class JsonSchema<T>(Dictionary<string, JsonSetter<T>> setters)
    where T : new()
{
    public T Read(JsonElement element)
    {
        JsonValues.RequireKind(element, JsonValueKind.Object);
        var target = new T();
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Null && setters.TryGetValue(JsonNames.ToCamel(property.Name), out var setter))
            {
                setter(target, property.Value);
            }
        }

        return target;
    }

    public void ReadEach(JsonElement array, List<T> into)
    {
        foreach (var element in JsonValues.Items(array))
        {
            into.Add(Read(element));
        }
    }
}
