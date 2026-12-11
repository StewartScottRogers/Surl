using System.Text.Json;

namespace Surl.Otlp;

/// <summary>Parses an OTLP JSON body into a <see cref="JsonDocument" />, turning bad JSON and too-deep nesting into a named failure.</summary>
internal static class OtlpJsonDocuments
{
    private const int MaximumJsonDepth = 512;

    public static JsonDocument Parse(ReadOnlyMemory<byte> body)
    {
        try
        {
            return JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = MaximumJsonDepth });
        }
        catch (JsonException)
        {
            throw new OtlpMalformedException(OtlpMalformed.InvalidJson);
        }
    }
}
