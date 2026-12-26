using System.Buffers;
using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Splits a TCP or TLS stream into syslog messages (ADR-0232 decision 5). The first byte of each
/// frame chooses its framing: <c>1</c> to <c>9</c> starts a byte count (RFC 6587 section 3.4.1,
/// RFC 5425 section 4.3), <c>&lt;</c> ends at a line feed (RFC 6587 section 3.4.2), and anything
/// else has no stated end. It never holds more than the limit of one frame.
/// </summary>
public sealed class SyslogFrameReader
{
    private readonly IConnection connection;
    private readonly long limit;
    private readonly byte[] buffer = new byte[4096];
    private int start;
    private int end;
    private bool ended;

    /// <summary>Creates a reader over <paramref name="connection"/>.</summary>
    /// <param name="connection">The sender's connection. Nothing is written to it.</param>
    /// <param name="maxMessageBytes">
    /// The longest message, framing not counted (<c>--max-message</c>); 0 for the largest .NET byte array.
    /// </param>
    public SyslogFrameReader(IConnection connection, long maxMessageBytes)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentOutOfRangeException.ThrowIfNegative(maxMessageBytes);
        this.connection = connection;
        limit = maxMessageBytes == 0 ? Array.MaxLength : Math.Min(maxMessageBytes, Array.MaxLength);
    }

    /// <summary>
    /// The bytes, framing included, of the frame the stream ended or the read was cancelled inside;
    /// 0 when the last frame read was whole.
    /// </summary>
    public long UnfinishedByteCount { get; private set; }

    /// <summary>
    /// Reads the next frame. A sender that ends the stream inside a frame, by closing or resetting,
    /// has what arrived returned as malformed. After <see cref="SyslogFrameKind.TooLong"/>, and at
    /// the end of the stream, the answer is <see langword="null"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancelled when Surl closes: the unfinished frame is then discarded.</param>
    /// <returns>The frame, or <see langword="null"/> when there are no more.</returns>
    public async ValueTask<SyslogFrame?> ReadAsync(CancellationToken cancellationToken)
    {
        while (await HasByteAsync(cancellationToken))
        {
            UnfinishedByteCount = 0;
            var first = buffer[start];
            var frame = first switch
            {
                >= (byte)'1' and <= (byte)'9' => await ReadCountedAsync(cancellationToken),
                (byte)'<' => await ReadLineFeedEndedAsync(cancellationToken),
                _ => await ReadWithNoStatedEndAsync(
                    new ArrayBufferWriter<byte>(),
                    first == '0' ? "count starts with 0" : "frame starts with neither a digit nor '<'",
                    cancellationToken),
            };
            if (frame is not null)
            {
                UnfinishedByteCount = frame.IsCutOff ? UnfinishedByteCount : 0;
                return frame;
            }
        }

        return null;
    }

    // MSG-LEN SP SYSLOG-MSG. Null when the stream ends with no byte of the message.
    private async ValueTask<SyslogFrame?> ReadCountedAsync(CancellationToken cancellationToken)
    {
        var digits = new ArrayBufferWriter<byte>();
        long count = 0;
        while (await HasByteAsync(cancellationToken))
        {
            var next = buffer[start];
            if (next == ' ')
            {
                Consume(1);
                return await ReadCountedMessageAsync((int)count, cancellationToken);
            }

            if (!char.IsAsciiDigit((char)next))
            {
                return await ReadWithNoStatedEndAsync(digits, "count is not followed by a space", cancellationToken);
            }

            Consume(1);
            digits.Write([next]);
            count = (count * 10) + (next - '0');
            if (count > limit)
            {
                return RefuseTooLong();
            }
        }

        return null;
    }

    private async ValueTask<SyslogFrame?> ReadCountedMessageAsync(int count, CancellationToken cancellationToken)
    {
        var message = new ArrayBufferWriter<byte>();
        while (message.WrittenCount < count && await HasByteAsync(cancellationToken))
        {
            var taken = Math.Min(count - message.WrittenCount, end - start);
            message.Write(buffer.AsSpan(start, taken));
            Consume(taken);
        }

        if (message.WrittenCount == count)
        {
            return new SyslogFrame(SyslogFrameKind.Message, message.WrittenMemory);
        }

        return message.WrittenCount == 0
            ? null
            : CutOff(message, string.Create(CultureInfo.InvariantCulture, $"connection ended after {message.WrittenCount} of {count} bytes"));
    }

    private async ValueTask<SyslogFrame?> ReadLineFeedEndedAsync(CancellationToken cancellationToken)
    {
        var message = new ArrayBufferWriter<byte>();
        return await ReadLineAsync(message, cancellationToken) switch
        {
            LineEnd.LineFeed => new SyslogFrame(SyslogFrameKind.Message, message.WrittenMemory),
            LineEnd.EndOfStream => CutOff(message, "connection ended before the line feed"),
            _ => RefuseTooLong(),
        };
    }

    // The one place for the specification's gap, a frame no framing gives an end to (ADR-0232
    // decision 5, Surl's proposal, awaiting Stewart): read to the next line feed or the end of the
    // stream, keep those bytes as malformed, and go on. Nothing is kept when there are none.
    private async ValueTask<SyslogFrame?> ReadWithNoStatedEndAsync(
        ArrayBufferWriter<byte> message, string reason, CancellationToken cancellationToken)
    {
        var lineEnd = await ReadLineAsync(message, cancellationToken);
        if (lineEnd == LineEnd.PastTheLimit)
        {
            return RefuseTooLong();
        }

        // Digits of a bad count are already in the message, so it is empty only for an empty line.
        return message.WrittenCount == 0
            ? null
            : new SyslogFrame(SyslogFrameKind.Malformed, message.WrittenMemory, reason, lineEnd == LineEnd.EndOfStream);
    }

    // Appends to line up to the next line feed, which is consumed and not appended.
    private async ValueTask<LineEnd> ReadLineAsync(ArrayBufferWriter<byte> line, CancellationToken cancellationToken)
    {
        while (await HasByteAsync(cancellationToken))
        {
            var feed = buffer.AsSpan(start, end - start).IndexOf((byte)'\n');
            var taken = feed < 0 ? end - start : feed;
            if (line.WrittenCount + (long)taken > limit)
            {
                return LineEnd.PastTheLimit;
            }

            line.Write(buffer.AsSpan(start, taken));
            Consume(taken);
            if (feed >= 0)
            {
                Consume(1);
                return LineEnd.LineFeed;
            }
        }

        return LineEnd.EndOfStream;
    }

    // Takes buffered bytes into the frame being read.
    private void Consume(int count)
    {
        start += count;
        UnfinishedByteCount += count;
    }

    // Whether a byte is buffered, reading more when none is. False once the stream has ended.
    private async ValueTask<bool> HasByteAsync(CancellationToken cancellationToken)
    {
        if (start < end)
        {
            return true;
        }

        if (ended)
        {
            return false;
        }

        start = 0;
        end = await ReadOrEndAsync(cancellationToken);
        ended = end == 0;
        return !ended;
    }

    // A reset, or TLS with no close_notify, is the sender ending the connection too.
    private async ValueTask<int> ReadOrEndAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await connection.ReadAsync(buffer, cancellationToken);
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private SyslogFrame RefuseTooLong()
    {
        ended = true;
        start = end;
        return new SyslogFrame(SyslogFrameKind.TooLong, ReadOnlyMemory<byte>.Empty);
    }

    private static SyslogFrame CutOff(ArrayBufferWriter<byte> message, string reason) =>
        new(SyslogFrameKind.Malformed, message.WrittenMemory, reason, IsCutOff: true);

    private enum LineEnd
    {
        LineFeed,
        EndOfStream,
        PastTheLimit,
    }
}
