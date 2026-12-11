namespace Surl.TunnelIp;

/// <summary>A bounded first-in first-out byte buffer that grows as needed up to its capacity (receive and send buffers).</summary>
internal sealed class ByteQueue(int capacity)
{
    private byte[] buffer = [];
    private int head;

    /// <summary>How many bytes are queued.</summary>
    internal int Count { get; private set; }

    /// <summary>How many more bytes fit.</summary>
    internal int Free => capacity - Count;

    /// <summary>Queues as much of <paramref name="source"/> as fits.</summary>
    /// <returns>How many bytes were queued.</returns>
    internal int Enqueue(ReadOnlySpan<byte> source)
    {
        var accepted = Math.Min(source.Length, Free);
        Grow(Count + accepted);
        for (var written = 0; written < accepted;)
        {
            var tail = (head + Count) % buffer.Length;
            var run = Math.Min(accepted - written, buffer.Length - tail);
            source.Slice(written, run).CopyTo(buffer.AsSpan(tail));
            Count += run;
            written += run;
        }

        return accepted;
    }

    /// <summary>Copies bytes that start <paramref name="offset"/> into the queue, without removing them.</summary>
    /// <returns>How many bytes were copied: at most the destination's length and what is queued after the offset.</returns>
    internal int Peek(int offset, Span<byte> destination)
    {
        var copied = Math.Min(destination.Length, Count - offset);
        for (var done = 0; done < copied;)
        {
            var start = (head + offset + done) % buffer.Length;
            var run = Math.Min(copied - done, buffer.Length - start);
            buffer.AsSpan(start, run).CopyTo(destination[done..]);
            done += run;
        }

        return copied;
    }

    /// <summary>Copies and removes bytes from the front.</summary>
    /// <returns>How many bytes were taken.</returns>
    internal int Dequeue(Span<byte> destination)
    {
        var taken = Peek(0, destination);
        Discard(taken);
        return taken;
    }

    /// <summary>Removes <paramref name="count"/> bytes from the front.</summary>
    internal void Discard(int count)
    {
        head = (head + count) % Math.Max(buffer.Length, 1);
        Count -= count;
    }

    private void Grow(int needed)
    {
        if (needed <= buffer.Length)
        {
            return;
        }

        var larger = new byte[Math.Min(capacity, Math.Max(needed, Math.Max(buffer.Length * 2, 256)))];
        Peek(0, larger);
        buffer = larger;
        head = 0;
    }
}
