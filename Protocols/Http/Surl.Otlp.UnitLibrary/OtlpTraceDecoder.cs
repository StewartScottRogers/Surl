namespace Surl.Otlp;

/// <summary>
/// Decodes an <c>ExportTraceServiceRequest</c> in protobuf or in OTLP's JSON mapping. A malformed body is a named result,
/// never an exception out of this class.
/// </summary>
public static class OtlpTraceDecoder
{
    /// <summary>Decodes a protobuf body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The spans, or the named failure.</returns>
    public static OtlpTraceDecodeResult DecodeProtobuf(ReadOnlyMemory<byte> body)
    {
        try
        {
            return new OtlpTraceDecodeResult(ProtobufTraceSchemas.Export.Read(body).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpTraceDecodeResult([], failure.Malformed);
        }
    }

    /// <summary>Decodes a JSON body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The spans, or the named failure.</returns>
    public static OtlpTraceDecodeResult DecodeJson(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = OtlpJsonDocuments.Parse(body);
            return new OtlpTraceDecodeResult(JsonTraceSchemas.Export.Read(document.RootElement).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpTraceDecodeResult([], failure.Malformed);
        }
    }
}
