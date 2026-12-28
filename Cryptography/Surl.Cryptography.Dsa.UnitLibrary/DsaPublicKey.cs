using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.Dsa;

/// <summary>
/// A DSA public key: the domain parameters p, q and g (FIPS 186-4, section 4.1) and the public
/// value y. It may hold any numbers, a peer's included: <see cref="FipsDsa.Verify"/> answers
/// that nothing verifies under values that form no key.
/// </summary>
/// <param name="P">The prime modulus.</param>
/// <param name="Q">The prime order of g.</param>
/// <param name="G">The generator.</param>
/// <param name="Y">The public value, g^x mod p.</param>
public sealed record DsaPublicKey(BigInteger P, BigInteger Q, BigInteger G, BigInteger Y)
{
    /// <summary>The public key held by the base class library's unsigned big-endian fields.</summary>
    /// <param name="parameters">Parameters holding p, q, g and y.</param>
    /// <returns>The key.</returns>
    public static DsaPublicKey FromParameters(DSAParameters parameters) =>
        new(Unsigned(parameters.P), Unsigned(parameters.Q), Unsigned(parameters.G), Unsigned(parameters.Y));

    private static BigInteger Unsigned(byte[]? bigEndian)
    {
        ArgumentNullException.ThrowIfNull(bigEndian, "parameters");

        return new BigInteger(bigEndian, isUnsigned: true, isBigEndian: true);
    }
}
