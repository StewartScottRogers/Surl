using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>Verifies a signature the blind protocol produced (RFC 9474 section 4.5): an RSASSA-PSS verification (RFC 8017 section 8.1.2).</summary>
public static class BlindRsaVerifier
{
    /// <summary>Checks <paramref name="signature" /> over <paramref name="preparedMessage" />.</summary>
    /// <param name="variant">The variant the signature was made under.</param>
    /// <param name="publicKey">The signer's public key.</param>
    /// <param name="preparedMessage">The prepared message (<c>input_msg</c>): for a randomized variant, its 32-byte prefix included.</param>
    /// <param name="signature">The signature, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes.</param>
    /// <returns>True when the signature is valid; false for any other signature, including one of the wrong length.</returns>
    public static bool Verify(BlindRsaVariant variant, BlindRsaPublicKey publicKey, ReadOnlySpan<byte> preparedMessage, ReadOnlySpan<byte> signature)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (signature.Length != publicKey.ModulusLength)
        {
            return false;
        }

        var representative = ModularArithmetic.ToInteger(signature);
        if (representative >= publicKey.Modulus)
        {
            return false;
        }

        var encodedMessage = BigInteger.ModPow(representative, publicKey.Exponent, publicKey.Modulus);
        return PssEncoding.Matches(preparedMessage, encodedMessage, publicKey.ModulusBits - 1, variant.SaltLength);
    }
}
