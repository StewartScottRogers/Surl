using System.Security.Cryptography;

namespace Surl.Cryptography.Voprf;

/// <summary><c>expand_message_xmd</c> of RFC 9380 section 5.3.1, for SHA-256, SHA-384 and SHA-512.</summary>
internal static class ExpandMessageXmd
{
    /// <summary>The longest domain separation tag this implementation takes; longer ones need the RFC's hashing of the tag.</summary>
    internal const int MaximumDomainSeparationTagLength = 255;

    /// <summary>The most bytes one call can ask for (<c>len_in_bytes</c> is two bytes in the message prime).</summary>
    internal const int MaximumOutputLength = 65535;

    /// <summary>Expands a message into <paramref name="outputLength" /> uniform bytes.</summary>
    /// <exception cref="ArgumentException">The hash is not SHA-256, SHA-384 or SHA-512, the tag is empty or over 255 bytes, or the output is empty, over 65535 bytes or needs more than 255 blocks.</exception>
    internal static byte[] Expand(
        ReadOnlySpan<byte> message,
        ReadOnlySpan<byte> domainSeparationTag,
        int outputLength,
        HashAlgorithmName hash)
    {
        var (hashLength, blockLength) = HashLengths(hash);
        var blocks = (outputLength + hashLength - 1) / hashLength;
        ValidateRequest(domainSeparationTag.Length, outputLength, blocks);

        byte[] tagPrime = [.. domainSeparationTag, (byte)domainSeparationTag.Length];
        var first = HashAll(hash, new byte[blockLength], message.ToArray(), [(byte)(outputLength >> 8), (byte)outputLength, 0], tagPrime);
        var previous = HashAll(hash, first, [1], tagPrime);
        var uniform = new byte[blocks * hashLength];
        previous.CopyTo(uniform, 0);
        for (var index = 2; index <= blocks; index++)
        {
            previous = HashAll(hash, Xor(first, previous), [(byte)index], tagPrime);
            previous.CopyTo(uniform, (index - 1) * hashLength);
        }

        return uniform[..outputLength];
    }

    private static (int HashLength, int BlockLength) HashLengths(HashAlgorithmName hash) => hash.Name switch
    {
        nameof(HashAlgorithmName.SHA256) => (32, 64),
        nameof(HashAlgorithmName.SHA384) => (48, 128),
        nameof(HashAlgorithmName.SHA512) => (64, 128),
        _ => throw new ArgumentException("only SHA-256, SHA-384 and SHA-512 are supported", nameof(hash)),
    };

    private static void ValidateRequest(int tagLength, int outputLength, int blocks)
    {
        if (tagLength is 0 or > MaximumDomainSeparationTagLength)
        {
            throw new ArgumentException("the domain separation tag must be 1 to 255 bytes", "domainSeparationTag");
        }

        if (outputLength is < 1 or > MaximumOutputLength || blocks > 255)
        {
            throw new ArgumentException("the output length must be 1 to 65535 bytes and at most 255 hash blocks", nameof(outputLength));
        }
    }

    private static byte[] Xor(byte[] left, byte[] right)
    {
        var result = new byte[left.Length];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = (byte)(left[index] ^ right[index]);
        }

        return result;
    }

    private static byte[] HashAll(HashAlgorithmName hash, params byte[][] parts)
    {
        using var hasher = IncrementalHash.CreateHash(hash);
        foreach (var part in parts)
        {
            hasher.AppendData(part);
        }

        return hasher.GetHashAndReset();
    }
}
