namespace Surl.Otlp;

/// <summary>Carries a named failure from deep in a decoder to the one public method that turns it into a result.</summary>
internal sealed class OtlpMalformedException(OtlpMalformed malformed) : Exception("The OTLP export is malformed.")
{
    public OtlpMalformed Malformed { get; } = malformed;
}
