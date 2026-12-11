namespace Surl.Otlp;

internal delegate void ProtobufSetter<T>(T target, ProtobufField field);

/// <summary>A message type as a table from field number to the code that stores that field; a field not in the table is skipped.</summary>
internal sealed class ProtobufSchema<T>(Dictionary<int, ProtobufSetter<T>> setters)
    where T : new()
{
    public T Read(ReadOnlyMemory<byte> message)
    {
        var target = new T();
        foreach (var field in ProtobufFields.Of(message))
        {
            if (setters.TryGetValue(field.FieldNumber, out var setter))
            {
                setter(target, field);
            }
        }

        return target;
    }
}
