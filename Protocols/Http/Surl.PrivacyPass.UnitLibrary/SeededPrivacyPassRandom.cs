using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass;

/// <summary>
/// Repeatable bytes for a test (<c>--privacy-pass-seed</c>, ADR-0224 decision 8): HMAC-SHA256 in counter mode, keyed by the
/// seed (8 bytes, big-endian), over the label's UTF-8 bytes and a block counter (8 bytes, big-endian). One instance is one
/// stream: the same seed and label give the same bytes, another label gives other bytes. The bytes are guessable.
/// </summary>
public sealed class SeededPrivacyPassRandom : IPrivacyPassRandom
{
    /// <summary>The label of the issuer key's stream.</summary>
    public const string KeyLabel = "key";

    /// <summary>The label of minted tokens' nonces.</summary>
    public const string NonceLabel = "nonce";

    /// <summary>The label of the type 1 issuer key's stream.</summary>
    public const string VoprfKeyLabel = "voprf-key";

    private readonly object _gate = new();
    private readonly byte[] _key = new byte[sizeof(long)];
    private readonly byte[] _label;
    private byte[] _block = [];
    private int _position;
    private long _nextBlockNumber;

    /// <summary>Starts the stream of a label.</summary>
    /// <param name="seed">The seed, 0 or more.</param>
    /// <param name="label">The stream's name, not empty.</param>
    /// <exception cref="ArgumentOutOfRangeException">The seed is negative.</exception>
    /// <exception cref="ArgumentException">The label is empty.</exception>
    public SeededPrivacyPassRandom(long seed, string label)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        ArgumentException.ThrowIfNullOrEmpty(label);
        BinaryPrimitives.WriteInt64BigEndian(_key, seed);
        _label = Encoding.UTF8.GetBytes(label);
    }

    /// <inheritdoc />
    public void NextBytes(Span<byte> destination)
    {
        lock (_gate)
        {
            while (!destination.IsEmpty)
            {
                if (_position == _block.Length)
                {
                    ComputeNextBlock();
                }

                var taken = Math.Min(destination.Length, _block.Length - _position);
                _block.AsSpan(_position, taken).CopyTo(destination);
                _position += taken;
                destination = destination[taken..];
            }
        }
    }

    private void ComputeNextBlock()
    {
        var message = new byte[_label.Length + sizeof(long)];
        _label.CopyTo(message, 0);
        BinaryPrimitives.WriteInt64BigEndian(message.AsSpan(_label.Length), _nextBlockNumber);
        _block = HMACSHA256.HashData(_key, message);
        _position = 0;
        _nextBlockNumber++;
    }
}
