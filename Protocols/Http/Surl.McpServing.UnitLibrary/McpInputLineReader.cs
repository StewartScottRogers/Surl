using System.Buffers;

namespace Surl.McpServing;

/// <summary>
/// Reads newline-delimited messages from a stream for <see cref="McpStreamSession" /> (ADR-0103 decision 1):
/// a trailing <c>\r</c> before the <c>\n</c> is dropped, an empty line is skipped, and a line longer than
/// <see cref="LongestMessageBytes" /> is read to its newline and discarded, never buffered past it.
/// </summary>
internal sealed class McpInputLineReader
{
    private const byte LineFeed = (byte)'\n';

    private const byte CarriageReturn = (byte)'\r';

    private readonly Stream _input;

    private readonly byte[] _buffer;

    private readonly ArrayBufferWriter<byte> _line = new();

    private readonly McpDiscardedRequestIdScanner _idScanner = new();

    private int _start;

    private int _end;

    private bool _discarding;

    /// <summary>Initializes a new instance of the <see cref="McpInputLineReader" /> class.</summary>
    /// <param name="input">The stream the client writes its messages to.</param>
    /// <param name="maximumMessageBytes">The longest message accepted, in bytes, the line terminator excluded.</param>
    /// <param name="bufferBytes">How many bytes one read from <paramref name="input" /> asks for.</param>
    /// <param name="maximumBufferedLineBytes">
    /// The most bytes of one line the reader holds, a trailing <c>\r</c> included; at least 2.
    /// <see langword="null" /> means <see cref="Array.MaxLength" />, the longest a line held in one array can be.
    /// </param>
    internal McpInputLineReader(Stream input, int maximumMessageBytes, int bufferBytes = 16 * 1024, int? maximumBufferedLineBytes = null)
    {
        _input = input;
        _buffer = new byte[bufferBytes];
        LongestMessageBytes = Math.Min(maximumMessageBytes, (maximumBufferedLineBytes ?? Array.MaxLength) - 1);
    }

    /// <summary>
    /// Gets the longest message the reader returns, the line terminator excluded: the message limit, or one
    /// byte under the most it holds of a line (room for a <c>\r</c>) when that is less (ADR-0103 amendment 8).
    /// </summary>
    internal int LongestMessageBytes { get; }

    /// <summary>
    /// Gets the <c>id</c> of the last line <see cref="ReadAsync" /> discarded for being too long, or
    /// <see langword="null" /> when that line's id could not be read (ADR-0103 amendment 1).
    /// </summary>
    internal JsonRpcRequestId? DiscardedRequestId { get; private set; }

    /// <summary>Reads the next message.</summary>
    /// <param name="cancellationToken">Cancels the wait for input.</param>
    /// <returns>
    /// The next message's bytes; an empty array for a line that was longer than the limit and was discarded;
    /// or <see langword="null" /> when the input has ended. An unterminated last line counts as a message.
    /// </returns>
    internal async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (_start == _end)
            {
                _start = 0;
                _end = await _input.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (_end == 0)
                {
                    return EndLine();
                }
            }

            if (TakeBufferedLine() is { } line)
            {
                return line;
            }
        }
    }

    // Consumes buffered bytes up to and including the next newline; returns a finished line, or null when
    // the buffer ran out first or the line was empty.
    private byte[]? TakeBufferedLine()
    {
        ReadOnlySpan<byte> buffered = _buffer.AsSpan(_start, _end - _start);
        int newline = buffered.IndexOf(LineFeed);
        ReadOnlySpan<byte> taken = newline < 0 ? buffered : buffered[..newline];
        Append(taken);
        _start += newline < 0 ? taken.Length : newline + 1;
        return newline < 0 ? null : EndLine();
    }

    // The longest message excludes the terminator, so one byte more is kept for a \r that may precede the
    // newline. The sum is in long: what is held plus what has arrived may pass int.MaxValue.
    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (_discarding)
        {
            _idScanner.Feed(bytes);
            return;
        }

        if ((long)_line.WrittenCount + bytes.Length > LongestMessageBytes + 1)
        {
            _discarding = true;
            _idScanner.Feed(_line.WrittenSpan);
            _idScanner.Feed(bytes);
            _line.Clear();
            return;
        }

        _line.Write(bytes);
    }

    // Ends the line being read: null for an empty line (or none at the end of input), an empty array for a
    // discarded one, and the message's bytes otherwise.
    private byte[]? EndLine()
    {
        if (_discarding)
        {
            _discarding = false;
            return EndDiscardedLine();
        }

        ReadOnlySpan<byte> line = _line.WrittenSpan;
        if (line.EndsWith(CarriageReturn))
        {
            line = line[..^1];
        }

        if (line.Length > LongestMessageBytes)
        {
            _idScanner.Feed(line);
            _line.Clear();
            return EndDiscardedLine();
        }

        byte[]? message = line.Length == 0 ? null : line.ToArray();
        _line.Clear();
        return message;
    }

    private byte[] EndDiscardedLine()
    {
        DiscardedRequestId = _idScanner.Finish();
        return [];
    }
}
