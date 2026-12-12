using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>
/// RSA key generation over a caller-supplied byte stream, so a seeded stream (<see cref="SeededRandomByteSource" />) gives the same
/// key every time. The BCL's <c>RSA.Create</c> cannot be seeded (ADR-0224). The public exponent is 65537.
/// </summary>
public static class BlindRsaKeyGenerator
{
    /// <summary>The public exponent every generated key has.</summary>
    public const int PublicExponent = 65537;

    private static readonly int[] SmallPrimes = [2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89, 97];

    /// <summary>Builds a key of <paramref name="modulusBits" /> bits from the byte stream: the same stream gives the same key.</summary>
    /// <param name="random">The byte stream; each prime reads from it until a candidate passes.</param>
    /// <param name="modulusBits">The modulus length, a multiple of 16 and at least <see cref="BlindRsaPublicKey.MinimumModulusBits" />; 2048 by default.</param>
    /// <returns>The private key, with its public key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The modulus length is below 1024 or not a multiple of 16.</exception>
    public static BlindRsaPrivateKey Generate(IRandomByteSource random, int modulusBits = 2048)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (modulusBits < BlindRsaPublicKey.MinimumModulusBits || modulusBits % 16 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(modulusBits), modulusBits, "The modulus must be at least 1024 bits and a multiple of 16.");
        }

        var primeP = GeneratePrime(random, modulusBits / 2);
        var primeQ = GeneratePrime(random, modulusBits / 2);
        return BlindRsaPrivateKey.FromPrimes(primeP, primeQ, PublicExponent);
    }

    /// <summary>Whether <paramref name="candidate" /> is prime by trial division and Miller-Rabin to twelve fixed bases (the first twelve primes).</summary>
    /// <param name="candidate">Any integer.</param>
    /// <returns>True for a prime; false for a composite, with a probability of error that is negligible for a random candidate.</returns>
    internal static bool IsProbablePrime(BigInteger candidate)
    {
        if (candidate < 2)
        {
            return false;
        }

        foreach (var smallPrime in SmallPrimes)
        {
            if (candidate == smallPrime)
            {
                return true;
            }

            if ((candidate % smallPrime).IsZero)
            {
                return false;
            }
        }

        return PassesMillerRabin(candidate);
    }

    /// <summary>A prime that <c>65537</c> is coprime to minus one.</summary>
    internal static bool IsSuitablePrime(BigInteger candidate) =>
        IsProbablePrime(candidate) && BigInteger.GreatestCommonDivisor(PublicExponent, candidate - 1).IsOne;

    private static BigInteger GeneratePrime(IRandomByteSource random, int bits)
    {
        var bytes = new byte[bits / 8];
        while (true)
        {
            random.Fill(bytes);
            bytes[0] |= 0xC0;
            bytes[^1] |= 0x01;
            var candidate = ModularArithmetic.ToInteger(bytes);
            if (IsSuitablePrime(candidate))
            {
                return candidate;
            }
        }
    }

    private static bool PassesMillerRabin(BigInteger candidate)
    {
        var candidateMinusOne = candidate - 1;
        var oddPart = candidateMinusOne;
        var doublings = 0;
        while (oddPart.IsEven)
        {
            oddPart >>= 1;
            doublings++;
        }

        for (var index = 0; index < 12; index++)
        {
            if (IsWitness(SmallPrimes[index], candidate, oddPart, doublings))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsWitness(BigInteger baseValue, BigInteger candidate, BigInteger oddPart, int doublings)
    {
        var candidateMinusOne = candidate - 1;
        var value = BigInteger.ModPow(baseValue, oddPart, candidate);
        if (value.IsOne || value == candidateMinusOne)
        {
            return false;
        }

        for (var round = 1; round < doublings; round++)
        {
            value = value * value % candidate;
            if (value == candidateMinusOne)
            {
                return false;
            }
        }

        return true;
    }
}
