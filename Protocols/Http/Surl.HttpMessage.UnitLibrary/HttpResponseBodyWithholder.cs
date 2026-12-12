using System.Buffers;
using System.Text;

namespace Surl.HttpMessage;

/// <summary>
/// Follows the HTTP/1.x responses a server writes on one connection and writes them for the exchange log with the
/// body of each response to a claimed request replaced by <c>****</c> (ADR-0182, amendment 38). The request side
/// says, request by request in order, whether the response to it is to be withheld; the responses are then framed
/// by <c>Content-Length</c>, chunking or the end of the connection, as RFC 9112 section 6.3 says, so the next head
/// is found on a persistent connection. Nothing is held back: every byte is written, or withheld, as it arrives.
/// </summary>
internal sealed class HttpResponseBodyWithholder
{
    private const int LongestHeadLineKept = 8192;
    private const byte CarriageReturn = 0x0D;
    private const byte LineFeed = 0x0A;

    private enum State
    {
        Head,
        CountedBody,
        UntilClose,
        ChunkSizeLine,
        ChunkData,
        ChunkDataEnd,
        Trailers,
        PassThrough,
    }

    private readonly Queue<(bool Withhold, bool IsHeadRequest)> expected = new();
    private readonly List<byte> line = [];
    private State state = State.Head;
    private bool withholdingBody;
    private bool markerWritten;
    private bool sawHeadLine;
    private int statusCode;
    private long contentLength = -1;
    private bool chunked;
    private long remaining;
    private long chunkSize;
    private bool inChunkExtension;

    /// <summary>
    /// Says that a request was read whose response is next in line.
    /// </summary>
    /// <param name="withholdBody">Whether the body of its response is withheld.</param>
    /// <param name="isHeadRequest">Whether the request was <c>HEAD</c>, so its response has no body.</param>
    public void ExpectResponse(bool withholdBody, bool isHeadRequest) => expected.Enqueue((withholdBody, isHeadRequest));

    /// <summary>
    /// Takes the next bytes the server wrote and writes what may be logged.
    /// </summary>
    /// <param name="sent">The bytes sent.</param>
    /// <param name="output">Where the loggable bytes are appended.</param>
    public void Redact(ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output)
    {
        var index = 0;
        while (index < sent.Length)
        {
            index += state switch
            {
                State.CountedBody or State.ChunkData => TakeCountedBytes(sent[index..], output),
                State.UntilClose => TakeBodyBytes(sent[index..], output),
                State.PassThrough => TakeAll(sent[index..], output),
                _ => TakeLineByte(sent[index], output),
            };
        }
    }

    private static int TakeAll(ReadOnlySpan<byte> bytes, ArrayBufferWriter<byte> output)
    {
        output.Write(bytes);

        return bytes.Length;
    }

    private int TakeBodyBytes(ReadOnlySpan<byte> bytes, ArrayBufferWriter<byte> output)
    {
        if (!withholdingBody)
        {
            output.Write(bytes);
        }
        else if (!markerWritten)
        {
            output.Write(LineBytesRedactorMask);
            markerWritten = true;
        }

        return bytes.Length;
    }

    private int TakeCountedBytes(ReadOnlySpan<byte> bytes, ArrayBufferWriter<byte> output)
    {
        var take = (int)Math.Min(remaining, bytes.Length);
        TakeBodyBytes(bytes[..take], output);
        remaining -= take;
        if (remaining == 0)
        {
            state = state == State.ChunkData ? State.ChunkDataEnd : State.Head;
            markerWritten = false;
        }

        return take;
    }

    // A byte of a head line, a chunk size line, the CRLF after chunk data, or a trailer line: all are written as sent.
    private int TakeLineByte(byte next, ArrayBufferWriter<byte> output)
    {
        output.Write([next]);
        switch (state)
        {
            case State.ChunkSizeLine:
                ReadChunkSizeByte(next);
                break;
            case State.ChunkDataEnd:
                if (next == LineFeed)
                {
                    StartChunkSizeLine();
                }

                break;
            default:
                ReadFieldLineByte(next);
                break;
        }

        return 1;
    }

    private void ReadFieldLineByte(byte next)
    {
        if (next != LineFeed)
        {
            if (line.Count < LongestHeadLineKept)
            {
                line.Add(next);
            }

            return;
        }

        var text = Encoding.Latin1.GetString([.. line]).TrimEnd('\r');
        line.Clear();
        if (text.Length > 0)
        {
            ReadFieldLine(text);
        }
        else if (state == State.Trailers)
        {
            state = State.Head;
        }
        else if (sawHeadLine)
        {
            EndHead();
        }
    }

    private void ReadFieldLine(string text)
    {
        if (state == State.Trailers)
        {
            return;
        }

        if (!sawHeadLine)
        {
            sawHeadLine = true;
            var fields = text.Split(' ', 3);
            statusCode = fields.Length > 1 && int.TryParse(fields[1], out var code) ? code : 0;

            return;
        }

        var colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0)
        {
            return;
        }

        var name = text[..colon].TrimEnd();
        var value = text[(colon + 1)..].Trim();
        if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
        {
            contentLength = long.TryParse(value, out var length) && length >= 0 ? length : -1;
        }
        else if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
        {
            chunked = value.Contains("chunked", StringComparison.OrdinalIgnoreCase);
        }
    }

    private void EndHead()
    {
        var isInterim = statusCode is >= 100 and < 200 && statusCode != 101;
        var isSwitch = statusCode == 101;
        var (withhold, isHead) = isInterim || isSwitch || expected.Count == 0 ? (false, false) : expected.Dequeue();
        var noBody = isInterim || isHead || statusCode is 204 or 304;
        var wasChunked = chunked;
        var length = contentLength;
        sawHeadLine = false;
        chunked = false;
        contentLength = -1;
        withholdingBody = withhold;
        markerWritten = false;
        if (isSwitch)
        {
            state = State.PassThrough;
        }
        else
        {
            StartBody(noBody, wasChunked, length);
        }
    }

    private void StartBody(bool noBody, bool isChunked, long length)
    {
        if (noBody)
        {
            state = State.Head;
        }
        else if (isChunked)
        {
            StartChunkSizeLine();
        }
        else if (length >= 0)
        {
            remaining = length;
            state = length == 0 ? State.Head : State.CountedBody;
        }
        else
        {
            state = State.UntilClose;
        }
    }

    private void StartChunkSizeLine()
    {
        state = State.ChunkSizeLine;
        chunkSize = 0;
        inChunkExtension = false;
    }

    private void ReadChunkSizeByte(byte next)
    {
        if (next == LineFeed)
        {
            EndChunkSizeLine();
        }
        else if (next is (byte)';' or CarriageReturn)
        {
            inChunkExtension = true;
        }
        else if (!inChunkExtension && Uri.IsHexDigit((char)next))
        {
            var digit = next <= (byte)'9' ? next - '0' : (next | 0x20) - 'a' + 10;
            chunkSize = ((chunkSize << 4) | (long)digit) & long.MaxValue;
        }
    }

    private void EndChunkSizeLine()
    {
        if (chunkSize == 0)
        {
            state = State.Trailers;
            line.Clear();
        }
        else
        {
            remaining = chunkSize;
            state = State.ChunkData;
            markerWritten = false;
        }
    }

    private static ReadOnlySpan<byte> LineBytesRedactorMask => "****"u8;
}
