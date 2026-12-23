using System.Collections.Concurrent;
using Surl.Hpack;
using Surl.Protocol.Abstractions;

namespace Surl.Http2;

/// <summary>
/// Writes the server's HTTP/2 frames to one connection, one whole frame at a time, so frames
/// the connection's reader and its streams' writers send at once never interleave (RFC 9113
/// section 4). It owns the connection's HPACK encoder and encodes each response header block
/// while it holds the connection, so blocks reach the client in the order the encoder's dynamic
/// table assumes (RFC 9113 section 4.3).
/// </summary>
/// <param name="connection">The connection frames are written to.</param>
internal sealed class Http2FrameWriter(IConnection connection)
{
    /// <summary>
    /// The longest payload the server sends: RFC 9113's initial <c>SETTINGS_MAX_FRAME_SIZE</c>,
    /// the least a client may advertise, so every client accepts it (ADR-0081, decision 6).
    /// </summary>
    public const int MaxPayloadLength = Http2FrameReader.DefaultMaxFrameSize;

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HpackEncoder encoder = new();
    private readonly ConcurrentDictionary<int, bool> endedAnswers = new();

    /// <summary>
    /// Whether a <c>HEADERS</c> or <c>DATA</c> carrying <c>END_STREAM</c> has been written on
    /// <paramref name="streamId"/> since it was last forgotten.
    /// </summary>
    /// <param name="streamId">The stream.</param>
    /// <returns><see langword="true"/> once the server's half of the stream has ended.</returns>
    public bool HasEndedAnswer(int streamId) => endedAnswers.ContainsKey(streamId);

    /// <summary>Drops what is remembered of a stream that is over.</summary>
    /// <param name="streamId">The stream.</param>
    public void ForgetStream(int streamId) => endedAnswers.TryRemove(streamId, out _);

    /// <summary>
    /// Writes one frame that ends no answer; a response's <c>DATA</c> and a stream's <c>WINDOW_UPDATE</c> go through
    /// <see cref="TryWriteStreamFrameAsync"/>.
    /// </summary>
    /// <param name="frame">The frame, its payload at most <see cref="MaxPayloadLength"/> bytes.</param>
    /// <param name="cancellationToken">Cuts the write off; the connection is then unusable.</param>
    /// <returns>A task that completes when the frame is written.</returns>
    public async Task WriteAsync(Http2Frame frame, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await connection.WriteAsync(Http2FrameEncoder.Encode(frame), cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Writes one <c>DATA</c> or <c>WINDOW_UPDATE</c> frame of a stream unless an <c>RST_STREAM</c> has closed the stream,
    /// asked while the connection is held: a reset is recorded before the server's own <c>RST_STREAM</c> asks for the
    /// connection, so no such frame follows one.
    /// </summary>
    /// <param name="frame">The frame, its payload at most <see cref="MaxPayloadLength"/> bytes.</param>
    /// <param name="isClosedByRstStream">Whether an <c>RST_STREAM</c> has closed the frame's stream.</param>
    /// <param name="cancellationToken">Cuts the write off; the connection is then unusable.</param>
    /// <returns><see langword="true"/> once the frame is written; <see langword="false"/> when the stream is closed and nothing is written.</returns>
    public async Task<bool> TryWriteStreamFrameAsync(Http2Frame frame, Func<bool> isClosedByRstStream, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (isClosedByRstStream())
            {
                return false;
            }

            await connection.WriteAsync(Http2FrameEncoder.Encode(frame), cancellationToken);
            RememberAnswerEnd(frame.StreamId, frame is Http2DataFrame { EndStream: true });

            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Encodes <paramref name="fields"/> as one header block and writes it on
    /// <paramref name="streamId"/>: one <c>HEADERS</c> frame, followed by <c>CONTINUATION</c>s
    /// when the block is longer than <see cref="MaxPayloadLength"/>, with nothing between them.
    /// Nothing is written once an <c>RST_STREAM</c> has closed the stream, asked while the connection is held and before the
    /// fields are encoded, so the encoder's dynamic table never holds what the client was not sent (RFC 9113 section 4.3).
    /// A block once begun is written whole: it is one write, which a reset arriving during it does not cut off.
    /// </summary>
    /// <param name="streamId">The stream.</param>
    /// <param name="fields">The fields, pseudo-header fields first.</param>
    /// <param name="endStream">Whether the <c>HEADERS</c> frame ends the stream.</param>
    /// <param name="isClosedByRstStream">Whether an <c>RST_STREAM</c> has closed the stream.</param>
    /// <param name="cancellationToken">Cuts the write off; the connection is then unusable.</param>
    /// <returns><see langword="true"/> once the block is written; <see langword="false"/> when the stream is closed and nothing is written.</returns>
    public async Task<bool> TryWriteHeaderBlockAsync(int streamId, IEnumerable<HpackHeaderField> fields, bool endStream, Func<bool> isClosedByRstStream, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (isClosedByRstStream())
            {
                return false;
            }

            await connection.WriteAsync(HeaderBlockFrames(streamId, encoder.Encode(fields), endStream), cancellationToken);
            RememberAnswerEnd(streamId, endStream);

            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Applies the client's <c>SETTINGS_HEADER_TABLE_SIZE</c> to the encoder before the next block.
    /// </summary>
    /// <param name="headerTableSize">The size the client's decoder allows.</param>
    /// <param name="cancellationToken">Cuts the wait for the connection off.</param>
    /// <returns>A task that completes when the size is applied.</returns>
    public async Task SetClientHeaderTableSizeAsync(uint headerTableSize, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            encoder.SetPeerMaximumTableSize((int)Math.Min(headerTableSize, int.MaxValue));
        }
        finally
        {
            gate.Release();
        }
    }

    private void RememberAnswerEnd(int streamId, bool endsStream)
    {
        if (endsStream)
        {
            endedAnswers[streamId] = true;
        }
    }

    private static byte[] HeaderBlockFrames(int streamId, byte[] block, bool endStream)
    {
        using var frames = new MemoryStream();
        var length = Math.Min(block.Length, MaxPayloadLength);
        frames.Write(Http2FrameEncoder.Encode(new Http2HeadersFrame(streamId, block[..length], endStream, length == block.Length)));
        for (var offset = length; offset < block.Length; offset += length)
        {
            length = Math.Min(block.Length - offset, MaxPayloadLength);
            var endHeaders = offset + length == block.Length;
            frames.Write(Http2FrameEncoder.Encode(new Http2ContinuationFrame(streamId, block[offset..(offset + length)], endHeaders)));
        }

        return frames.ToArray();
    }
}
