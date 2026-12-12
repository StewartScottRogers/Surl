namespace Surl.Compression;

/// <summary>Builds the code lengths of a prefix code from symbol counts, and the canonical codes of RFC 7932 section 3.2 from lengths.</summary>
internal static class BrotliHuffmanLengths
{
    /// <summary>
    /// The Huffman code length of every symbol that has a non-zero count, none longer than <paramref name="maximumLength"/>
    /// (counts are halved, never below 1, until the longest fits); 0 for the others. A single used symbol gets length 1.
    /// Ties break by creation order, so the same counts always give the same lengths.
    /// </summary>
    public static int[] Build(long[] counts, int maximumLength)
    {
        long[] scaled = [.. counts];
        while (true)
        {
            int[] lengths = BuildUnlimited(scaled);
            if (lengths.Max() <= maximumLength)
            {
                return lengths;
            }

            for (int symbol = 0; symbol < scaled.Length; symbol++)
            {
                scaled[symbol] = (scaled[symbol] + 1) >> 1;
            }
        }
    }

    /// <summary>The canonical code of every symbol (RFC 7932 section 3.2): shorter codes first, equal lengths in symbol order.</summary>
    public static int[] CanonicalCodes(int[] lengths)
    {
        int[] lengthCounts = new int[lengths.Max() + 2];
        foreach (int length in lengths.Where(length => length > 0))
        {
            lengthCounts[length]++;
        }

        int[] nextCode = new int[lengthCounts.Length];
        for (int length = 2; length < nextCode.Length; length++)
        {
            nextCode[length] = (nextCode[length - 1] + lengthCounts[length - 1]) << 1;
        }

        int[] codes = new int[lengths.Length];
        for (int symbol = 0; symbol < lengths.Length; symbol++)
        {
            codes[symbol] = lengths[symbol] > 0 ? nextCode[lengths[symbol]]++ : 0;
        }

        return codes;
    }

    private static int[] BuildUnlimited(long[] counts)
    {
        int[] lengths = new int[counts.Length];
        int[] leafSymbols = [.. Enumerable.Range(0, counts.Length).Where(symbol => counts[symbol] > 0)];
        if (leafSymbols.Length == 1)
        {
            lengths[leafSymbols[0]] = 1;
            return lengths;
        }

        int nodeCount = (2 * leafSymbols.Length) - 1;
        long[] weights = new long[nodeCount];
        int[] parents = new int[nodeCount];
        PriorityQueue<int, (long Weight, int Order)> queue = new();
        for (int leaf = 0; leaf < leafSymbols.Length; leaf++)
        {
            weights[leaf] = counts[leafSymbols[leaf]];
            queue.Enqueue(leaf, (weights[leaf], leaf));
        }

        for (int node = leafSymbols.Length; node < nodeCount; node++)
        {
            int first = queue.Dequeue();
            int second = queue.Dequeue();
            weights[node] = weights[first] + weights[second];
            parents[first] = node;
            parents[second] = node;
            queue.Enqueue(node, (weights[node], node));
        }

        for (int leaf = 0; leaf < leafSymbols.Length; leaf++)
        {
            for (int node = leaf; node != nodeCount - 1; node = parents[node])
            {
                lengths[leafSymbols[leaf]]++;
            }
        }

        return lengths;
    }
}
