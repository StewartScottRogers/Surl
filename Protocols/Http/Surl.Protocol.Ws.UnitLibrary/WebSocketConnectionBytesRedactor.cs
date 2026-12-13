using System.Buffers;
using Surl.Http2;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>
/// The redactor of one <c>ws</c> or <c>wss</c> connection that may be HTTP/2 (ADR-0182 decision 7; ADR-0227 decision 1): it
/// moves to <see cref="Http2RequestBytesRedactor"/> when the first bytes are the client preface, and otherwise judges
/// every byte as <see cref="WebSocketUpgradeHeadBytesRedactor"/> does. Every <c>DATA</c> payload of an extended
/// <c>CONNECT</c> is withheld both ways, as a tunnel's are, since each stream of such a connection is a WebSocket.
/// </summary>
internal sealed class WebSocketConnectionBytesRedactor : ISentBytesRedactor
{
    private readonly WebSocketUpgradeHeadBytesRedactor http1 = new();
    // The predicate claims no path: a non-null one is what makes the redactor withhold the DATA the server sends on a CONNECT stream too.
    private readonly Http2RequestBytesRedactor http2 = new([], string.IsNullOrEmpty);
    private readonly List<byte> undecided = [];
    private bool decidedFirstBytes;
    private bool isHttp2;

    /// <inheritdoc/>
    public void Redact(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        if (!decidedFirstBytes)
        {
            DecideFromFirstBytes(received, output);

            return;
        }

        Current.Redact(received, output);
    }

    /// <inheritdoc/>
    public void ObserveSent(ReadOnlySpan<byte> sent) => Current.ObserveSent(sent);

    /// <inheritdoc/>
    public void RedactSent(ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output)
    {
        if (isHttp2)
        {
            http2.RedactSent(sent, output);

            return;
        }

        output.Write(sent);
    }

    /// <inheritdoc/>
    public void Flush(ArrayBufferWriter<byte> output)
    {
        if (!decidedFirstBytes)
        {
            Decide(false, output);
        }

        Current.Flush(output);
    }

    private IReceivedBytesRedactor Current => isHttp2 ? http2 : http1;

    // The preface starts "PRI * HTTP/2.0"; no HTTP/1.x method does, so the first bytes tell them apart.
    private void DecideFromFirstBytes(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        undecided.AddRange(received.ToArray());
        var preface = Http2ConnectionPreface.Preface;
        var compared = Math.Min(undecided.Count, preface.Length);
        for (var index = 0; index < compared; index++)
        {
            if (undecided[index] != preface[index])
            {
                Decide(false, output);

                return;
            }
        }

        if (undecided.Count >= preface.Length)
        {
            Decide(true, output);
        }
    }

    private void Decide(bool http2Preface, ArrayBufferWriter<byte> output)
    {
        decidedFirstBytes = true;
        isHttp2 = http2Preface;
        var held = undecided.ToArray();
        undecided.Clear();
        Current.Redact(held, output);
    }
}
