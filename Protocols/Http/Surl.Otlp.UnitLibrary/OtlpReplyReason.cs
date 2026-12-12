using System.Text;
using System.Text.Json;

namespace Surl.Otlp;

/// <summary>
/// Says in words why <see cref="OtlpReceiver" /> refused an export, from the reply it made, so a caller that is not an HTTP server
/// (the <c>otlp</c> store's <c>add_export</c>) refuses with the reason a peer would have been given. The words are the fixed ones of
/// <see cref="OtlpStatusWriter" />, never any input.
/// </summary>
public static class OtlpReplyReason
{
    private const string UnsupportedContentType = "content type is not application/json or application/x-protobuf";

    /// <summary>The reason a reply refused an export.</summary>
    /// <param name="reply">A reply whose status is not 200.</param>
    /// <returns>The fixed message of its <c>google.rpc.Status</c>, or the words for a <c>415</c>.</returns>
    public static string Of(OtlpReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.ContentType is null)
        {
            return UnsupportedContentType;
        }

        // JSON: {"code":3,"message":"..."}. Protobuf: 0x08 code, 0x12 length, message (every message is under 128 bytes).
        if (reply.ContentType == "application/json")
        {
            using var status = JsonDocument.Parse(reply.Body);

            return status.RootElement.GetProperty("message").GetString()!;
        }

        return Encoding.ASCII.GetString(reply.Body, 4, reply.Body[3]);
    }
}
