using System.Globalization;

namespace Surl.Otlp;

/// <summary>Reads <c>KeyValue</c> and <c>AnyValue</c> messages (common.proto), nested to <see cref="OtlpValue.MaximumNesting" />.</summary>
internal static class ProtobufValues
{
    public static OtlpAttribute ReadKeyValue(ReadOnlyMemory<byte> message, int depth)
    {
        var key = string.Empty;
        var value = OtlpValue.None;
        foreach (var field in ProtobufFields.Of(message))
        {
            if (field.FieldNumber == 1)
            {
                key = field.ReadString();
            }
            else if (field.FieldNumber == 2)
            {
                value = ReadAnyValue(field.ReadBytes(), depth);
            }
        }

        return new OtlpAttribute(key, value);
    }

    public static OtlpValue ReadAnyValue(ReadOnlyMemory<byte> message, int depth)
    {
        if (depth > OtlpValue.MaximumNesting)
        {
            throw new OtlpMalformedException(OtlpMalformed.NestingTooDeep);
        }

        var value = OtlpValue.None;
        foreach (var field in ProtobufFields.Of(message))
        {
            value = ReadValueField(field, depth) ?? value;
        }

        return value;
    }

    private static OtlpValue? ReadValueField(ProtobufField field, int depth) => field.FieldNumber switch
    {
        1 => OtlpValue.Scalar("string", field.ReadString()),
        2 => OtlpValue.Scalar("bool", field.ReadVarint() != 0 ? "true" : "false"),
        3 => OtlpValue.Scalar("int", ((long)field.ReadVarint()).ToString(CultureInfo.InvariantCulture)),
        4 => OtlpValue.Scalar("double", BitConverter.UInt64BitsToDouble(field.ReadFixed64()).ToString("R", CultureInfo.InvariantCulture)),
        5 => OtlpValue.Array(ReadValues(field.ReadBytes(), depth, (item, next) => ReadAnyValue(item, next))),
        6 => OtlpValue.KeyValueList(ReadValues(field.ReadBytes(), depth, (item, next) => ReadKeyValue(item, next))),
        7 => OtlpValue.Scalar("bytes", Convert.ToBase64String(field.ReadBytes().Span)),
        _ => null,
    };

    private static List<T> ReadValues<T>(ReadOnlyMemory<byte> container, int depth, Func<ReadOnlyMemory<byte>, int, T> readItem)
    {
        var items = new List<T>();
        foreach (var field in ProtobufFields.Of(container))
        {
            if (field.FieldNumber == 1)
            {
                items.Add(readItem(field.ReadBytes(), depth + 1));
            }
        }

        return items;
    }
}
