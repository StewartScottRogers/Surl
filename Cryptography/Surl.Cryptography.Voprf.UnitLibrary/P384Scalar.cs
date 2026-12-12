using System.Numerics;

namespace Surl.Cryptography.Voprf;

/// <summary>Scalars modulo the group order <c>n</c>: reading, writing, inversion and random choice.</summary>
internal static class P384Scalar
{
    /// <summary>How many 48-byte draws <see cref="RandomNonZero" /> makes before it decides the source is broken.</summary>
    internal const int MaximumRandomAttempts = 64;

    private static readonly BigInteger InverseExponent = P384Curve.GroupOrder - 2;

    /// <summary><c>DeserializeScalar</c> of RFC 9497 section 4.4 that also refuses zero: 48 bytes, big-endian, in <c>[1, n - 1]</c>.</summary>
    internal static bool TryDeserializeNonZero(ReadOnlySpan<byte> encoded, out BigInteger scalar)
    {
        var parsed = TryDeserialize(encoded, out scalar);
        return parsed && !scalar.IsZero;
    }

    /// <summary><c>DeserializeScalar</c> of RFC 9497 section 4.4: 48 bytes, big-endian, in <c>[0, n - 1]</c>.</summary>
    internal static bool TryDeserialize(ReadOnlySpan<byte> encoded, out BigInteger scalar)
    {
        scalar = BigInteger.Zero;
        if (encoded.Length != P384Curve.FieldLength)
        {
            return false;
        }

        scalar = IntegerEncoding.ReadBigEndian(encoded);
        return scalar < P384Curve.GroupOrder;
    }

    internal static byte[] Serialize(BigInteger scalar) => IntegerEncoding.ToFixedLength(scalar, P384Curve.FieldLength);

    internal static BigInteger Reduce(BigInteger value)
    {
        var remainder = value % P384Curve.GroupOrder;
        return remainder.Sign < 0 ? remainder + P384Curve.GroupOrder : remainder;
    }

    /// <summary>The inverse of a non-zero scalar, by Fermat's little theorem (<c>n</c> is prime).</summary>
    internal static BigInteger Invert(BigInteger scalar) => BigInteger.ModPow(scalar, InverseExponent, P384Curve.GroupOrder);

    /// <summary>A uniformly random scalar in <c>[1, n - 1]</c> by rejection sampling (RFC 9497 section 4.7.1).</summary>
    /// <exception cref="InvalidOperationException">The source gave only unusable bytes in <see cref="MaximumRandomAttempts" /> draws.</exception>
    internal static BigInteger RandomNonZero(IRandomByteSource random)
    {
        Span<byte> candidate = stackalloc byte[P384Curve.FieldLength];
        for (var attempt = 0; attempt < MaximumRandomAttempts; attempt++)
        {
            random.Fill(candidate);
            if (TryDeserializeNonZero(candidate, out var scalar))
            {
                return scalar;
            }
        }

        throw new InvalidOperationException("the random byte source gave no usable scalar");
    }
}
