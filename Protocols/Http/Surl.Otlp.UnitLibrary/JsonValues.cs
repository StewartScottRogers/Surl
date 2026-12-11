using System.Globalization;
using System.Text.Json;

namespace Surl.Otlp;

/// <summary>Reads JSON scalars as OTLP's JSON mapping gives them: 64-bit integers as strings or numbers, enums as integers.</summary>
internal static class JsonValues
{
    public static void RequireKind(JsonElement element, JsonValueKind kind)
    {
        if (element.ValueKind != kind)
        {
            throw new OtlpMalformedException(OtlpMalformed.WrongJsonType);
        }
    }

    public static IEnumerable<JsonElement> Items(JsonElement array)
    {
        RequireKind(array, JsonValueKind.Array);
        return array.EnumerateArray();
    }

    public static string ReadString(JsonElement element)
    {
        RequireKind(element, JsonValueKind.String);
        return element.GetString()!;
    }

    public static ulong ReadUInt64(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.TryGetUInt64(out var number) ? number : throw OutOfRange(),
        JsonValueKind.String => ulong.TryParse(element.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var text) ? text : throw OutOfRange(),
        _ => throw new OtlpMalformedException(OtlpMalformed.WrongJsonType),
    };

    public static string ReadUInt64Text(JsonElement element) => NumberText.Of(ReadUInt64(element));

    public static uint ReadUInt32(JsonElement element) => NumberText.ToUInt32(ReadUInt64(element));

    public static string ReadInt64Text(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.TryGetInt64(out var number) ? number.ToString(CultureInfo.InvariantCulture) : throw OutOfRange(),
        JsonValueKind.String => long.TryParse(element.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var text)
            ? text.ToString(CultureInfo.InvariantCulture)
            : throw OutOfRange(),
        _ => throw new OtlpMalformedException(OtlpMalformed.WrongJsonType),
    };

    public static string ReadDoubleText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.GetDouble().ToString("R", CultureInfo.InvariantCulture),
        JsonValueKind.String => double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var text)
            ? text.ToString("R", CultureInfo.InvariantCulture)
            : throw OutOfRange(),
        _ => throw new OtlpMalformedException(OtlpMalformed.WrongJsonType),
    };
    public static ulong ReadEnum(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw new OtlpMalformedException(OtlpMalformed.EnumNotInteger);
        }

        return element.TryGetUInt64(out var value) ? value : throw new OtlpMalformedException(OtlpMalformed.NumberOutOfRange);
    }

    public static string ReadBase64Text(JsonElement element)
    {
        try
        {
            return Convert.ToBase64String(Convert.FromBase64String(ReadString(element)));
        }
        catch (FormatException)
        {
            throw new OtlpMalformedException(OtlpMalformed.InvalidBase64);
        }
    }

    public static bool ReadBool(JsonElement element)
    {
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new OtlpMalformedException(OtlpMalformed.WrongJsonType);
        }

        return element.GetBoolean();
    }

    public static string ReadBoolText(JsonElement element) => ReadBool(element) ? "true" : "false";

    /// <summary>Reads a JSON array, one text per item, onto the end of a list.</summary>
    public static void ReadTexts(JsonElement array, List<string> into, Func<JsonElement, string> readItem) =>
        into.AddRange(Items(array).Select(readItem));

    private static OtlpMalformedException OutOfRange() => new(OtlpMalformed.NumberOutOfRange);
}


