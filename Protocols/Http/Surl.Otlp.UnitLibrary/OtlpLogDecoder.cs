namespace Surl.Otlp;

/// <summary>
/// Decodes an <c>ExportLogsServiceRequest</c> in protobuf or in OTLP's JSON mapping. A malformed body is a named result,
/// never an exception out of this class.
/// </summary>
public static class OtlpLogDecoder
{
    /// <summary>Decodes a protobuf body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The log records, or the named failure.</returns>
    public static OtlpLogDecodeResult DecodeProtobuf(ReadOnlyMemory<byte> body)
    {
        try
        {
            return new OtlpLogDecodeResult(ProtobufLogSchemas.Export.Read(body).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpLogDecodeResult([], failure.Malformed);
        }
    }

    /// <summary>Decodes a JSON body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The log records, or the named failure.</returns>
    public static OtlpLogDecodeResult DecodeJson(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = OtlpJsonDocuments.Parse(body);
            return new OtlpLogDecodeResult(JsonLogSchemas.Export.Read(document.RootElement).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpLogDecodeResult([], failure.Malformed);
        }
    }
}
