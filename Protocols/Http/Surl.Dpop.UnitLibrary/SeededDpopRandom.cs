using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.Dpop;

/// <summary>
/// Repeatable nonce bytes for a test (<c>--dpop-seed</c>): HMAC-SHA256 in counter mode keyed by the seed over the label
/// (<c>as</c> or <c>rs</c>) and a counter, one counter per label. The same seed gives the same bytes; the nonces are guessable.
/// </summary>
public sealed class SeededDpopRandom : IDpopRandom
{
    private const int BlockBytes = 32;

    private readonly object _gate = new();
    private readonly byte[] _key = new byte[sizeof(long)];
    private readonly Dictionary<DpopNonceLabel, long> _blocksDrawn = [];

    /// <summary>Makes a seeded source.</summary>
    /// <param name="seed">The seed, 0 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException">The seed is negative.</exception>
    public SeededDpopRandom(long seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        BinaryPrimitives.WriteInt64BigEndian(_key, seed);
    }

    /// <inheritdoc />
    public void Fill(DpopNonceLabel label, Span<byte> destination)
    {
        lock (_gate)
        {
            while (!destination.IsEmpty)
            {
                var block = NextBlock(label);
                var taken = Math.Min(block.Length, destination.Length);
                block.AsSpan(0, taken).CopyTo(destination);
                destination = destination[taken..];
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<DpopNonceLabel, long> Positions()
    {
        lock (_gate)
        {
            return new Dictionary<DpopNonceLabel, long>(_blocksDrawn);
        }
    }

    /// <inheritdoc />
    public void Restore(IReadOnlyDictionary<DpopNonceLabel, long> positions)
    {
        lock (_gate)
        {
            _blocksDrawn.Clear();

            foreach (var position in positions)
            {
                _blocksDrawn[position.Key] = position.Value;
            }
        }
    }

    /// <inheritdoc />
    public void Restart()
    {
        lock (_gate)
        {
            _blocksDrawn.Clear();
        }
    }

    private byte[] NextBlock(DpopNonceLabel label)
    {
        _blocksDrawn.TryGetValue(label, out var counter);
        _blocksDrawn[label] = counter + 1;

        var name = Encoding.ASCII.GetBytes(label == DpopNonceLabel.AuthorizationServer ? "as" : "rs");
        var message = new byte[name.Length + sizeof(long)];
        name.CopyTo(message, 0);
        BinaryPrimitives.WriteInt64BigEndian(message.AsSpan(name.Length), counter);

        return HMACSHA256.HashData(_key, message);
    }
}
