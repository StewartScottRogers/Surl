namespace Surl.Otlp;

/// <summary>Walks a message's fields, turning the reader's named failure into the exception the decoders catch once.</summary>
internal static class ProtobufFields
{
    public static IEnumerable<ProtobufField> Of(ReadOnlyMemory<byte> message)
    {
        var reader = new ProtobufReader(message);
        while (!reader.IsAtEnd)
        {
            var failure = reader.TryReadField(out var field);
            if (failure != OtlpMalformed.None)
            {
                throw new OtlpMalformedException(failure);
            }

            yield return field;
        }
    }
}
