namespace Surl.Mcp;

/// <summary>
/// Reads one stream a line at a time for the front door, keeping each line's bytes, its <c>\n</c> included, so that
/// they are passed on unchanged. A line longer than the limit comes in pieces. A cancelled read loses nothing: the
/// read of the stream stays running and the next call takes it.
/// </summary>
/// <param name="source">The stream to read; a read that throws <see cref="IOException"/> ends it.</param>
/// <param name="maximumPieceBytes">The length at which a line with no end yet is returned as a piece.</param>
internal sealed class FrontDoorLineReader(Stream source, int maximumPieceBytes = int.MaxValue)
{
    private readonly byte[] chunk = new byte[65536];

    private readonly MemoryStream piece = new();

    private Task<int>? reading;

    private int offset;

    private int length;

    /// <summary>Reads the next line or piece of one.</summary>
    /// <param name="cancellationToken">Cancels this wait.</param>
    /// <returns>The bytes, or <see langword="null"/> when the stream has ended.</returns>
    public async Task<byte[]?> ReadAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (TakeLine() is { } line)
            {
                return line;
            }

            reading ??= ReadChunkAsync();
            length = await reading.WaitAsync(cancellationToken).ConfigureAwait(false);
            reading = null;
            offset = 0;
            if (length == 0)
            {
                return piece.Length == 0 ? null : TakePiece();
            }
        }
    }

    private async Task<int> ReadChunkAsync()
    {
        try
        {
            return await source.ReadAsync(chunk).ConfigureAwait(false);
        }
        catch (IOException)
        {
            return 0;
        }
    }

    // Moves the unread bytes of the chunk into the piece, up to and including the first line end.
    private byte[]? TakeLine()
    {
        var unread = chunk.AsSpan(offset, length - offset);
        int end = unread.IndexOf((byte)'\n');
        int count = end < 0 ? unread.Length : end + 1;
        piece.Write(unread[..count]);
        offset += count;
        return end >= 0 || piece.Length >= maximumPieceBytes ? TakePiece() : null;
    }

    private byte[] TakePiece()
    {
        var bytes = piece.ToArray();
        piece.SetLength(0);
        return bytes;
    }
}
