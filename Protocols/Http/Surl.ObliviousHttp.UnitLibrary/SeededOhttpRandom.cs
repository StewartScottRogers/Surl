using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.ObliviousHttp;

/// <summary>
/// Repeatable random bytes for a test (ADR-0215 decision 8): HMAC-SHA256 in counter mode, keyed by the seed, over the label and a
/// block number, one stream per label. The same seed gives the same bytes for each label in the same order of draws. Guessable by
/// design; never a default.
/// </summary>
public sealed class SeededOhttpRandom : IOhttpRandom
{
    private const int BlockSize = 32;

    private readonly byte[] seedKey = new byte[sizeof(long)];

    private readonly Dictionary<string, long> positionsByLabel = [];

    private readonly Lock gate = new();

    /// <summary>Creates a source from <paramref name="seed" />.</summary>
    /// <param name="seed">The seed, 0 to 2^63-1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The seed is negative.</exception>
    public SeededOhttpRandom(long seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        BinaryPrimitives.WriteInt64BigEndian(seedKey, seed);
    }

    /// <inheritdoc />
    public void NextBytes(string label, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(label);
        lock (gate)
        {
            positionsByLabel.TryGetValue(label, out long position);
            int written = 0;
            while (written < destination.Length)
            {
                byte[] block = ComputeBlock(label, position / BlockSize);
                int offset = (int)(position % BlockSize);
                int count = Math.Min(BlockSize - offset, destination.Length - written);
                block.AsSpan(offset, count).CopyTo(destination[written..]);
                written += count;
                position += count;
            }

            positionsByLabel[label] = position;
        }
    }

    private byte[] ComputeBlock(string label, long blockNumber)
    {
        byte[] labelBytes = Encoding.UTF8.GetBytes(label);
        byte[] message = new byte[labelBytes.Length + 1 + sizeof(long)];
        labelBytes.CopyTo(message, 0);
        BinaryPrimitives.WriteInt64BigEndian(message.AsSpan(labelBytes.Length + 1), blockNumber);
        return HMACSHA256.HashData(seedKey, message);
    }
}
