using System.Buffers.Binary;
using System.Numerics;

namespace Surl.Cryptography.Blake2s;

/// <summary>Incremental BLAKE2s (RFC 7693): create it, <see cref="Update"/> any number of times, then <see cref="Finish"/> once.</summary>
public sealed class Blake2sHasher
{
    /// <summary>The longest output, in bytes.</summary>
    public const int MaximumHashLength = 32;

    /// <summary>The longest key, in bytes.</summary>
    public const int MaximumKeyLength = 32;

    private const int BlockLength = 64;

    private static readonly uint[] InitializationVector =
    [
        0x6A09E667, 0xBB67AE85, 0x3C6EF372, 0xA54FF53A, 0x510E527F, 0x9B05688C, 0x1F83D9AB, 0x5BE0CD19,
    ];

    private static readonly byte[][] Permutations =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
        [14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3],
        [11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4],
        [7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8],
        [9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13],
        [2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9],
        [12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11],
        [13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10],
        [6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5],
        [10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0],
    ];

    private readonly uint[] chainValue = new uint[8];
    private readonly byte[] buffer = new byte[BlockLength];
    private readonly int hashLength;
    private int bufferLength;
    private ulong countedBytes;
    private bool finished;

    /// <summary>Starts a hash of <paramref name="hashLength"/> bytes, keyed when <paramref name="key"/> is not empty.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The hash length is not 1 to 32 or the key is longer than 32 bytes.</exception>
    public Blake2sHasher(int hashLength, ReadOnlySpan<byte> key)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(hashLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hashLength, MaximumHashLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, MaximumKeyLength, nameof(key));

        this.hashLength = hashLength;
        InitializationVector.CopyTo(chainValue, 0);
        chainValue[0] ^= 0x01010000u ^ (uint)(key.Length << 8) ^ (uint)hashLength;

        if (key.Length > 0)
        {
            key.CopyTo(buffer);
            bufferLength = BlockLength;
        }
    }

    /// <summary>Adds <paramref name="data"/> to the message.</summary>
    /// <exception cref="InvalidOperationException">The hash is already finished.</exception>
    public void Update(ReadOnlySpan<byte> data)
    {
        ThrowIfFinished();
        while (data.Length > 0)
        {
            if (bufferLength == BlockLength)
            {
                Compress(isLastBlock: false);
                bufferLength = 0;
            }

            int taken = Math.Min(BlockLength - bufferLength, data.Length);
            data[..taken].CopyTo(buffer.AsSpan(bufferLength));
            bufferLength += taken;
            data = data[taken..];
        }
    }

    /// <summary>Ends the message and returns the hash.</summary>
    /// <exception cref="InvalidOperationException">The hash is already finished.</exception>
    public byte[] Finish()
    {
        ThrowIfFinished();
        finished = true;
        buffer.AsSpan(bufferLength).Clear();
        Compress(isLastBlock: true);

        byte[] fullHash = new byte[MaximumHashLength];
        for (int word = 0; word < chainValue.Length; word++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(fullHash.AsSpan(word * 4), chainValue[word]);
        }

        return fullHash.AsSpan(0, hashLength).ToArray();
    }

    private void ThrowIfFinished()
    {
        if (finished)
        {
            throw new InvalidOperationException("The BLAKE2s hash is already finished.");
        }
    }

    private void Compress(bool isLastBlock)
    {
        countedBytes += (ulong)bufferLength;

        Span<uint> message = stackalloc uint[16];
        for (int word = 0; word < 16; word++)
        {
            message[word] = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(word * 4));
        }

        Span<uint> state = stackalloc uint[16];
        chainValue.CopyTo(state);
        InitializationVector.CopyTo(state[8..]);
        state[12] ^= (uint)countedBytes;
        state[13] ^= (uint)(countedBytes >> 32);
        if (isLastBlock)
        {
            state[14] = ~state[14];
        }

        foreach (byte[] permutation in Permutations)
        {
            Round(state, message, permutation);
        }

        for (int word = 0; word < 8; word++)
        {
            chainValue[word] ^= state[word] ^ state[word + 8];
        }
    }

    private static void Round(Span<uint> state, ReadOnlySpan<uint> message, byte[] p)
    {
        Mix(state, 0, 4, 8, 12, message[p[0]], message[p[1]]);
        Mix(state, 1, 5, 9, 13, message[p[2]], message[p[3]]);
        Mix(state, 2, 6, 10, 14, message[p[4]], message[p[5]]);
        Mix(state, 3, 7, 11, 15, message[p[6]], message[p[7]]);
        Mix(state, 0, 5, 10, 15, message[p[8]], message[p[9]]);
        Mix(state, 1, 6, 11, 12, message[p[10]], message[p[11]]);
        Mix(state, 2, 7, 8, 13, message[p[12]], message[p[13]]);
        Mix(state, 3, 4, 9, 14, message[p[14]], message[p[15]]);
    }

    private static void Mix(Span<uint> v, int a, int b, int c, int d, uint x, uint y)
    {
        v[a] = v[a] + v[b] + x;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] += v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 12);
        v[a] = v[a] + v[b] + y;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 8);
        v[c] += v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 7);
    }
}
