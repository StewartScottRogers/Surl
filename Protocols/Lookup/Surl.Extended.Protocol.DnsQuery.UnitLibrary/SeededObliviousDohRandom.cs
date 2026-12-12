using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// A repeatable source (ADR-0222 decision 7): HMAC-SHA256 in counter mode, keyed by the seed, over a label naming the kind
/// and a block counter, one stream per kind. A seeded key is guessable, so the option that selects it is a loosening.
/// </summary>
public sealed class SeededObliviousDohRandom : IObliviousDohRandom
{
    private const int BlockSize = 32;

    private readonly byte[] key = new byte[sizeof(long)];
    private readonly Dictionary<ObliviousDohRandomKind, long> blocksDrawn = [];
    private readonly object gate = new();

    /// <summary>Creates a source whose streams depend on the seed alone.</summary>
    /// <param name="seed">The seed.</param>
    public SeededObliviousDohRandom(long seed)
    {
        BinaryPrimitives.WriteInt64BigEndian(key, seed);
    }

    /// <inheritdoc />
    public byte[] NextBytes(ObliviousDohRandomKind kind, int count)
    {
        var bytes = new byte[count];
        var label = Encoding.ASCII.GetBytes(kind.ToString());
        lock (gate)
        {
            blocksDrawn.TryGetValue(kind, out var block);
            for (var written = 0; written < count; written += BlockSize)
            {
                var message = new byte[label.Length + sizeof(long)];
                label.CopyTo(message, 0);
                BinaryPrimitives.WriteInt64BigEndian(message.AsSpan(label.Length), block++);
                var hash = HMACSHA256.HashData(key, message);
                hash.AsSpan(0, Math.Min(BlockSize, count - written)).CopyTo(bytes.AsSpan(written));
            }

            blocksDrawn[kind] = block;
        }

        return bytes;
    }
}
