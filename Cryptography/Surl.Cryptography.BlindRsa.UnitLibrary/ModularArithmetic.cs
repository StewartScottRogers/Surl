using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>The integer helpers RFC 9474 and RFC 8017 name: <c>inverse_mod</c>, <c>int_to_bytes</c> and <c>bytes_to_int</c>.</summary>
internal static class ModularArithmetic
{
    /// <summary>The multiplicative inverse of <paramref name="value" /> modulo <paramref name="modulus" />, by the extended Euclidean algorithm.</summary>
    /// <param name="value">An integer from 1 to <c>modulus - 1</c>.</param>
    /// <param name="modulus">The modulus.</param>
    /// <param name="inverse">The inverse, from 1 to <c>modulus - 1</c>, when there is one.</param>
    /// <returns>False when <paramref name="value" /> is outside 1 to <c>modulus - 1</c> or shares a factor with the modulus.</returns>
    public static bool TryInvert(BigInteger value, BigInteger modulus, out BigInteger inverse)
    {
        inverse = BigInteger.Zero;
        if (value <= 0 || value >= modulus)
        {
            return false;
        }

        BigInteger previousRemainder = value, remainder = modulus;
        BigInteger previousCoefficient = BigInteger.One, coefficient = BigInteger.Zero;
        while (!remainder.IsZero)
        {
            var quotient = previousRemainder / remainder;
            (previousRemainder, remainder) = (remainder, previousRemainder - (quotient * remainder));
            (previousCoefficient, coefficient) = (coefficient, previousCoefficient - (quotient * coefficient));
        }

        if (!previousRemainder.IsOne)
        {
            return false;
        }

        inverse = ((previousCoefficient % modulus) + modulus) % modulus;
        return true;
    }

    /// <summary><c>bytes_to_int</c>: big-endian unsigned bytes to an integer.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The integer.</returns>
    public static BigInteger ToInteger(ReadOnlySpan<byte> bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    /// <summary><c>int_to_bytes</c>: an integer as exactly <paramref name="length" /> big-endian bytes.</summary>
    /// <param name="value">A non-negative integer that fits in <paramref name="length" /> bytes.</param>
    /// <param name="length">The length of the result.</param>
    /// <returns>The bytes, left-padded with zeros.</returns>
    public static byte[] ToBytes(BigInteger value, int length)
    {
        var significant = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var result = new byte[length];
        significant.CopyTo(result, length - significant.Length);
        return result;
    }
}
