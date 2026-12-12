using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>An RSA public key (modulus and public exponent) for blind signatures.</summary>
public sealed class BlindRsaPublicKey
{
    /// <summary>The smallest modulus, in bits, the library accepts: it keeps EMSA-PSS with SHA-384 and a 48-byte salt well inside the encoded message.</summary>
    public const int MinimumModulusBits = 1024;

    /// <summary>Holds a public key after checking it is usable.</summary>
    /// <param name="modulus">The odd modulus <c>n</c>, at least <see cref="MinimumModulusBits" /> bits.</param>
    /// <param name="exponent">The odd public exponent <c>e</c>, at least 3.</param>
    /// <exception cref="ArgumentException">The modulus is too small or even, or the exponent is below 3 or even.</exception>
    public BlindRsaPublicKey(BigInteger modulus, BigInteger exponent)
    {
        if (modulus.GetBitLength() < MinimumModulusBits || modulus.IsEven || exponent < 3 || exponent.IsEven)
        {
            throw new ArgumentException("The RSA public key needs an odd modulus of at least 1024 bits and an odd exponent of at least 3.");
        }

        Modulus = modulus;
        Exponent = exponent;
    }

    /// <summary>The modulus <c>n</c>.</summary>
    public BigInteger Modulus { get; }

    /// <summary>The public exponent <c>e</c>.</summary>
    public BigInteger Exponent { get; }

    /// <summary>The length of the modulus in bits.</summary>
    public int ModulusBits => (int)Modulus.GetBitLength();

    /// <summary>The length of the modulus in bytes (<c>modulus_len</c> in RFC 9474): the length of a blinded message, a blind signature and a signature.</summary>
    public int ModulusLength => (ModulusBits + 7) / 8;
}
