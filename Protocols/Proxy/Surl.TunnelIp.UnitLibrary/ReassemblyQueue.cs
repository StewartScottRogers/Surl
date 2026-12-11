namespace Surl.TunnelIp;

/// <summary>
/// Holds the bytes that arrived ahead of the next expected one until the gap before them fills (RFC 9293 section 3.10.7.4). It keeps sorted,
/// separate runs of bytes that never overlap, never lie outside the receive window it is given, and number at most <see cref="MaximumBlocks"/>.
/// </summary>
internal sealed class ReassemblyQueue
{
    /// <summary>The most separate runs held; a segment that would start another is dropped and the peer retransmits it.</summary>
    internal const int MaximumBlocks = 32;

    private readonly List<Block> blocks = [];

    /// <summary>How many bytes are held.</summary>
    internal int Count => blocks.Sum(block => block.Bytes.Length);

    /// <summary>How many separate runs are held.</summary>
    internal int BlockCount => blocks.Count;

    /// <summary>Holds the part of <paramref name="payload"/> that lies inside the window; bytes held already are not changed.</summary>
    /// <param name="receiveNext">The next byte the connection expects; <paramref name="sequence"/> is ahead of it.</param>
    /// <param name="window">How many bytes after <paramref name="receiveNext"/> the connection can take.</param>
    /// <param name="sequence">The sequence number of the first payload byte.</param>
    /// <param name="payload">The segment's data.</param>
    internal void Add(uint receiveNext, int window, uint sequence, ReadOnlySpan<byte> payload)
    {
        var start = (int)(sequence - receiveNext);
        var length = Math.Min(payload.Length, window - start);
        if (length <= 0)
        {
            return;
        }

        var end = start + length;
        var touching = blocks.Where(block => Offset(block, receiveNext) <= end && Offset(block, receiveNext) + block.Bytes.Length >= start).ToList();
        if (touching.Count == 0 && blocks.Count >= MaximumBlocks)
        {
            return;
        }

        var mergedStart = Math.Min(start, touching.Select(block => Offset(block, receiveNext)).DefaultIfEmpty(start).Min());
        var mergedEnd = Math.Max(end, touching.Select(block => Offset(block, receiveNext) + block.Bytes.Length).DefaultIfEmpty(end).Max());
        var merged = new byte[mergedEnd - mergedStart];
        foreach (var block in touching)
        {
            block.Bytes.CopyTo(merged, Offset(block, receiveNext) - mergedStart);
        }

        payload[..length].CopyTo(merged.AsSpan(start - mergedStart));
        blocks.RemoveAll(touching.Contains);
        blocks.Add(new Block(unchecked(receiveNext + (uint)mergedStart), merged));
        blocks.Sort((left, right) => Offset(left, receiveNext).CompareTo(Offset(right, receiveNext)));
    }

    /// <summary>Moves the runs that now start at or before <paramref name="receiveNext"/> into <paramref name="destination"/> and drops those it has passed.</summary>
    /// <returns>The next byte expected after what was moved.</returns>
    internal uint TakeInOrder(uint receiveNext, ByteQueue destination)
    {
        while (blocks.Count > 0 && Offset(blocks[0], receiveNext) <= 0)
        {
            var block = blocks[0];
            blocks.RemoveAt(0);
            var skip = -Offset(block, receiveNext);
            if (skip < block.Bytes.Length)
            {
                receiveNext += (uint)destination.Enqueue(block.Bytes.AsSpan(skip));
            }
        }

        return receiveNext;
    }

    private static int Offset(Block block, uint receiveNext) => (int)(block.Start - receiveNext);

    private sealed record Block(uint Start, byte[] Bytes);
}
