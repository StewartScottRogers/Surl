namespace Surl.Otlp;

/// <summary>
/// Decodes an <c>ExportMetricsServiceRequest</c> in protobuf or in OTLP's JSON mapping. A malformed body is a named result,
/// never an exception out of this class.
/// </summary>
public static class OtlpMetricDecoder
{
    /// <summary>Decodes a protobuf body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The metrics, or the named failure.</returns>
    public static OtlpMetricDecodeResult DecodeProtobuf(ReadOnlyMemory<byte> body)
    {
        try
        {
            return new OtlpMetricDecodeResult(ProtobufMetricSchemas.Export.Read(body).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpMetricDecodeResult([], failure.Malformed);
        }
    }

    /// <summary>Decodes a JSON body.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The metrics, or the named failure.</returns>
    public static OtlpMetricDecodeResult DecodeJson(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = OtlpJsonDocuments.Parse(body);
            return new OtlpMetricDecodeResult(JsonMetricSchemas.Export.Read(document.RootElement).Build(), OtlpMalformed.None);
        }
        catch (OtlpMalformedException failure)
        {
            return new OtlpMetricDecodeResult([], failure.Malformed);
        }
    }
}
