using System.Buffers;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The redactor of one <c>grpc</c> or <c>grpcs</c> connection (ADR-0182, amendment 13; ADR-0116 decision 14):
/// the HTTP/2 header blocks are redacted by <see cref="Http2RequestBytesRedactor" /> when the connection's first
/// bytes are the HTTP/2 preface, and the HTTP/1.1 request heads of a gRPC-Web call by
/// <see cref="HttpRequestHeadBytesRedactor" /> when they are not. Either way the credentials, API keys and session
/// tokens of <see cref="HttpWithheldHeaderNames.ApiKeysAndSessionTokens" /> never reach the exchange log.
/// </summary>
internal sealed class GrpcConnectionBytesRedactor : IReceivedBytesRedactor
{
    private readonly Http2RequestBytesRedactor http2 = new(HttpWithheldHeaderNames.ApiKeysAndSessionTokens);
    private readonly HttpRequestHeadBytesRedactor http1 = new(HttpWithheldHeaderNames.ApiKeysAndSessionTokens);
    private readonly List<byte> undecided = [];
    private IReceivedBytesRedactor? chosen;

    /// <inheritdoc />
    public void Redact(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        if (chosen is not null)
        {
            chosen.Redact(received, output);
            return;
        }

        undecided.AddRange(received.ToArray());
        var preface = Http2ConnectionPreface.Preface;
        var compared = Math.Min(undecided.Count, preface.Length);
        if (!undecided.Take(compared).SequenceEqual(preface[..compared].ToArray()))
        {
            Choose(http1, output);
        }
        else if (undecided.Count >= preface.Length)
        {
            Choose(http2, output);
        }
    }

    /// <inheritdoc />
    public void ObserveSent(ReadOnlySpan<byte> sent)
    {
        // Nothing the server sends tells either redactor that the client's next line is a secret.
    }

    /// <inheritdoc />
    public void Flush(ArrayBufferWriter<byte> output)
    {
        if (chosen is null)
        {
            Choose(http1, output);
        }

        chosen!.Flush(output);
    }

    private void Choose(IReceivedBytesRedactor redactor, ArrayBufferWriter<byte> output)
    {
        chosen = redactor;
        var held = undecided.ToArray();
        undecided.Clear();
        redactor.Redact(held, output);
    }
}
