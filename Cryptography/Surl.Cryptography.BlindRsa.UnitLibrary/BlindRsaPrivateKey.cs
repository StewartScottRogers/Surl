using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>An RSA private key held in its CRT form (RFC 8017 section 3.2, second representation) with its public key.</summary>
public sealed class BlindRsaPrivateKey
{
    private readonly BigInteger _primeP;

    private readonly BigInteger _primeQ;

    private readonly BigInteger _exponentModPMinusOne;

    private readonly BigInteger _exponentModQMinusOne;

    private readonly BigInteger _inverseOfQModP;

    internal BlindRsaPrivateKey(
        BlindRsaPublicKey publicKey,
        BigInteger primeP,
        BigInteger primeQ,
        BigInteger exponentModPMinusOne,
        BigInteger exponentModQMinusOne,
        BigInteger inverseOfQModP)
    {
        PublicKey = publicKey;
        _primeP = primeP;
        _primeQ = primeQ;
        _exponentModPMinusOne = exponentModPMinusOne;
        _exponentModQMinusOne = exponentModQMinusOne;
        _inverseOfQModP = inverseOfQModP;
    }

    /// <summary>The public key that matches this private key.</summary>
    public BlindRsaPublicKey PublicKey { get; }

    /// <summary>Builds the private key of two primes and a public exponent. The primes are trusted to be prime.</summary>
    /// <param name="primeP">The prime <c>p</c>.</param>
    /// <param name="primeQ">The prime <c>q</c>, different from <paramref name="primeP" />.</param>
    /// <param name="publicExponent">The public exponent <c>e</c>, coprime to <c>p - 1</c> and <c>q - 1</c>.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The primes give an unusable modulus, are equal, or the exponent shares a factor with <c>p - 1</c> or <c>q - 1</c>.</exception>
    public static BlindRsaPrivateKey FromPrimes(BigInteger primeP, BigInteger primeQ, BigInteger publicExponent)
    {
        var publicKey = new BlindRsaPublicKey(primeP * primeQ, publicExponent);
        var exponentModPMinusOne = InvertOrThrow(publicExponent, primeP - 1);
        var exponentModQMinusOne = InvertOrThrow(publicExponent, primeQ - 1);
        var inverseOfQModP = InvertOrThrow(primeQ % primeP, primeP);
        return new BlindRsaPrivateKey(publicKey, primeP, primeQ, exponentModPMinusOne, exponentModQMinusOne, inverseOfQModP);
    }

    /// <summary>RSASP1 (RFC 8017 section 5.2.1) in the CRT form: <paramref name="message" /> raised to the private exponent modulo <c>n</c>.</summary>
    /// <param name="message">An integer from 0 to <c>n - 1</c>.</param>
    /// <returns>The signature representative.</returns>
    internal BigInteger ApplyPrivateExponent(BigInteger message)
    {
        var modP = BigInteger.ModPow(message, _exponentModPMinusOne, _primeP);
        var modQ = BigInteger.ModPow(message, _exponentModQMinusOne, _primeQ);
        var correction = ((_inverseOfQModP * (modP - modQ) % _primeP) + _primeP) % _primeP;
        return modQ + (_primeQ * correction);
    }

    private static BigInteger InvertOrThrow(BigInteger value, BigInteger modulus)
    {
        if (!ModularArithmetic.TryInvert(value, modulus, out var inverse))
        {
            throw new ArgumentException("The RSA primes and public exponent do not form a key: a value has no inverse.");
        }

        return inverse;
    }
}
