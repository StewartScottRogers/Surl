using System.Text;

namespace Surl.Otlp;

/// <summary>Writes the success body of an export: the empty response message in the request's encoding.</summary>
public static class OtlpResponseWriter
{
    /// <summary>The empty <c>Export*ServiceResponse</c>: zero bytes in protobuf, <c>{}</c> in JSON.</summary>
    /// <param name="encoding">The request's encoding.</param>
    /// <returns>The body.</returns>
    public static byte[] WriteEmptyResponse(OtlpEncoding encoding) =>
        encoding == OtlpEncoding.Json ? Encoding.ASCII.GetBytes("{}") : [];
}
