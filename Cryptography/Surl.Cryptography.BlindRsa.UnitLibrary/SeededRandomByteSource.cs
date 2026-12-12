using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa;

/// <summary>
/// A repeatable byte stream: block <c>i</c> is SHA-384 of the seed followed by <c>i</c> as eight big-endian bytes. The same
/// seed gives the same stream, which is what makes seeded key generation (<c>--privacy-pass-seed</c>, ADR-0224) repeat.
/// One instance is one stream and is not safe to share between threads.
/// </summary>
public sealed class SeededRandomByteSource : IRandomByteSource
{
    private readonly byte[] _seed;

    private byte[] _block = [];

    private int _position;

    private ulong _nextBlockNumber;

    /// <summary>Starts a stream from <paramref name="seed" />.</summary>
    /// <param name="seed">The seed bytes, of any length; copied.</param>
    public SeededRandomByteSource(ReadOnlySpan<byte> seed) => _seed = seed.ToArray();

    /// <inheritdoc />
    public void Fill(Span<byte> destination)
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

    private void ComputeNextBlock()
    {
        var input = new byte[_seed.Length + sizeof(ulong)];
        _seed.CopyTo(input, 0);
        BinaryPrimitives.WriteUInt64BigEndian(input.AsSpan(_seed.Length), _nextBlockNumber);
        _block = SHA384.HashData(input);
        _position = 0;
        _nextBlockNumber++;
    }
}
