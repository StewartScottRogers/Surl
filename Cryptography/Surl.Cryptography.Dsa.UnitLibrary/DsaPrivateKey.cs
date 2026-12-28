using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Dsa;

/// <summary>
/// A DSA private key as <see cref="FipsDsa"/> signs with it: the domain parameters p, q and g
/// (FIPS 186-4, section 4.1) and the private value x. The values are not checked; the caller
/// has them from a key it has already read. A class rather than a record, so x is never written
/// out by a generated <c>ToString</c>.
/// </summary>
/// <param name="p">The prime modulus.</param>
/// <param name="q">The prime order of g.</param>
/// <param name="g">The generator.</param>
/// <param name="x">The private value.</param>
public sealed class DsaPrivateKey(BigInteger p, BigInteger q, BigInteger g, BigInteger x)
{
    /// <summary>The prime modulus p.</summary>
    public BigInteger P { get; } = p;

    /// <summary>The prime order q of g.</summary>
    public BigInteger Q { get; } = q;

    /// <summary>The generator g.</summary>
    public BigInteger G { get; } = g;

    /// <summary>The private value x.</summary>
    public BigInteger X { get; } = x;

    /// <summary>The private key held by the base class library's unsigned big-endian fields.</summary>
    /// <param name="parameters">Parameters exported with the private value.</param>
    /// <returns>The key.</returns>
    public static DsaPrivateKey FromParameters(DSAParameters parameters) =>
        new(Unsigned(parameters.P), Unsigned(parameters.Q), Unsigned(parameters.G), Unsigned(parameters.X));

    private static BigInteger Unsigned(byte[]? bigEndian)
    {
        ArgumentNullException.ThrowIfNull(bigEndian, "parameters");

        return new BigInteger(bigEndian, isUnsigned: true, isBigEndian: true);
    }
}
