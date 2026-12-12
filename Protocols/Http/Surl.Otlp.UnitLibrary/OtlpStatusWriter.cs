using System.Text;

namespace Surl.Otlp;

/// <summary>
/// Writes the <c>google.rpc.Status</c> an OTLP/HTTP failure carries: code 3 (INVALID_ARGUMENT) and one fixed message from
/// a closed set naming the reason, never any of the peer's input.
/// </summary>
public static class OtlpStatusWriter
{
    private const int InvalidArgument = 3;

    private static readonly string[] Messages =
    [
        "malformed export",
        "truncated varint",
        "varint too long",
        "truncated field",
        "invalid field number",
        "unsupported wire type",
        "wrong wire type",
        "wrong id length",
        "invalid json",
        "wrong json type",
        "invalid hex id",
        "enum not an integer",
        "number out of range",
        "invalid base64",
        "nesting too deep",
        "invalid gzip",
        "export too large",
    ];

    /// <summary>The fixed message for a failure.</summary>
    /// <param name="malformed">The failure.</param>
    /// <returns>The message.</returns>
    public static string MessageFor(OtlpMalformed malformed) => Messages[(int)malformed];

    /// <summary>The <c>Status</c> body in an encoding.</summary>
    /// <param name="encoding">The request's encoding.</param>
    /// <param name="malformed">The failure.</param>
    /// <returns>The body: protobuf <c>code</c> (1) and <c>message</c> (2), or <c>{"code":3,"message":"..."}</c>.</returns>
    public static byte[] Write(OtlpEncoding encoding, OtlpMalformed malformed)
    {
        var message = MessageFor(malformed);
        if (encoding == OtlpEncoding.Json)
        {
            return Encoding.ASCII.GetBytes($"{{\"code\":{InvalidArgument},\"message\":\"{message}\"}}");
        }

        var text = Encoding.ASCII.GetBytes(message);
        // 0x08 = field 1 varint, 0x12 = field 2 length-delimited; every message is under 128 bytes, so one length byte.
        return [0x08, InvalidArgument, 0x12, (byte)text.Length, .. text];
    }
}
