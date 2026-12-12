using Surl.Hpack;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// Writes one call's response on its HTTP/2 stream (PROTOCOL-HTTP2 "Responses"; ADR-0116 decision 4):
/// Response-Headers before the first reply, each reply as a Length-Prefixed-Message, then Trailers -
/// or, when no reply was written, Trailers-Only, one header block holding both.
/// </summary>
/// <remarks>
/// For a gRPC-Web call (<paramref name="web" /> not <see langword="null" />; ADR-0116 amendment 2) the
/// Trailers after a reply are a trailers frame at the end of the body instead of a header block, and a
/// text reply writes each message and that frame as base64, each in one write.
/// </remarks>
/// <param name="stream">The call's stream.</param>
/// <param name="contentType">The response's <c>content-type</c>.</param>
/// <param name="web">How the gRPC-Web request asked to be answered, or <see langword="null" /> for a native call.</param>
internal sealed class GrpcResponseWriter(GrpcExchangeStream stream, string contentType, GrpcWebProfile? web = null)
{
    /// <summary>Whether Response-Headers have been written, so the end is Trailers and not Trailers-Only.</summary>
    public bool HasWrittenHeaders { get; private set; }

    /// <summary>Writes one reply, after the Response-Headers when it is the first.</summary>
    /// <param name="payload">The reply's protobuf bytes.</param>
    /// <returns>A task that completes when the reply is written.</returns>
    public async Task WriteReplyAsync(ReadOnlyMemory<byte> payload)
    {
        IsWritingReply = true;
        if (!HasWrittenHeaders)
        {
            HasWrittenHeaders = true;
            await stream.WriteHeadersAsync(
                [new(":status", "200"), new("content-type", contentType), new("grpc-accept-encoding", GrpcMessageDecompression.AcceptEncodingValue)],
                endStream: false);
        }

        await stream.WriteDataAsync(BodyBytes(LengthPrefixedMessage.WriteUncompressed(payload.Span)), endStream: false);
        IsWritingReply = false;
    }

    /// <summary>Whether a reply was being written when the call was cut off, so part of it may be on the wire.</summary>
    public bool IsWritingReply { get; private set; }

    /// <summary>
    /// Ends the call with <paramref name="status" />: Trailers after a reply, else Trailers-Only, either
    /// ending the stream.
    /// </summary>
    /// <param name="status">The status; its <c>grpc-message</c> is sent when its text is not empty.</param>
    /// <param name="metadata">Metadata sent after the status fields.</param>
    /// <returns>A task that completes when the block is written.</returns>
    public Task FinishAsync(GrpcStatus status, IReadOnlyList<KeyValuePair<string, string>> metadata) =>
        IsTrailersFrameEnd
            ? stream.WriteDataAsync(BodyBytes(GrpcWebTrailersFrame.Write(status, metadata)), endStream: true)
            : stream.WriteHeadersAsync(EndFields(status, metadata), endStream: true);

    /// <summary>
    /// Ends a call still open when the exchange was cancelled (ADR-0116 decision 4): <c>RST_STREAM</c>
    /// <c>CANCEL</c> when a reply was cut off mid-write, otherwise <see cref="GrpcStatus.ServerShuttingDown" />
    /// as Trailers or Trailers-Only, within the farewell's own write deadline. A gRPC-Web call that has
    /// written its Response-Headers ends with its trailers frame, which is body bytes: over HTTP/2 it is
    /// one <c>DATA</c> frame ending the stream, or a reset <c>CANCEL</c> when the windows cannot hold it.
    /// </summary>
    /// <returns>A task that completes when the end is written.</returns>
    public Task FinishAtShutdownAsync()
    {
        if (IsWritingReply)
        {
            return stream.WriteFarewellResetAsync();
        }

        return IsTrailersFrameEnd
            ? stream.WriteFarewellBodyAsync(BodyBytes(GrpcWebTrailersFrame.Write(GrpcStatus.ServerShuttingDown, [])))
            : stream.WriteFarewellTrailersAsync(EndFields(GrpcStatus.ServerShuttingDown, []));
    }

    // A gRPC-Web call that wrote a reply ends with a trailers frame in the body; every other end is a header block.
    private bool IsTrailersFrameEnd => web is not null && HasWrittenHeaders;

    // A text reply is base64, each write whole: padding included, so the client decodes it the moment it arrives.
    private ReadOnlyMemory<byte> BodyBytes(byte[] frame) =>
        web is { IsReplyText: true } ? System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(frame)) : frame;

    private List<HpackHeaderField> EndFields(GrpcStatus status, IReadOnlyList<KeyValuePair<string, string>> metadata)
    {
        var fields = new List<HpackHeaderField>();
        if (!HasWrittenHeaders)
        {
            fields.Add(new(":status", "200"));
            fields.Add(new("content-type", contentType));
        }

        fields.Add(new("grpc-status", status.StatusValue));
        if (status.Message.Length > 0)
        {
            fields.Add(new("grpc-message", status.MessageValue));
        }

        if (!HasWrittenHeaders)
        {
            fields.Add(new("grpc-accept-encoding", GrpcMessageDecompression.AcceptEncodingValue));
        }

        fields.AddRange(metadata.Select(field => new HpackHeaderField(field.Key, field.Value)));
        return fields;
    }
}
