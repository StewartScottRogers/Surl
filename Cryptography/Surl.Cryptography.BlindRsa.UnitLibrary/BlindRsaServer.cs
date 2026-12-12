using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa;

/// <summary>The signer's side of RFC 9474: <c>BlindSign</c> (section 4.3).</summary>
public static class BlindRsaServer
{
    /// <summary>Signs a blinded message with the private key and checks the result before returning it.</summary>
    /// <param name="privateKey">The signer's private key.</param>
    /// <param name="blindedMessage">The client's blinded message, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes.</param>
    /// <returns>The blind signature, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes.</returns>
    /// <exception cref="CryptographicException">The message has the wrong length, is not below the modulus, or the signing operation did not pass the RSA check (a "signing failure", section 4.3 step 4).</exception>
    public static byte[] BlindSign(BlindRsaPrivateKey privateKey, ReadOnlySpan<byte> blindedMessage)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        var publicKey = privateKey.PublicKey;
        if (blindedMessage.Length != publicKey.ModulusLength)
        {
            throw new CryptographicException("unexpected input size");
        }

        var message = ModularArithmetic.ToInteger(blindedMessage);
        if (message >= publicKey.Modulus)
        {
            throw new CryptographicException("message representative out of range");
        }

        var signature = privateKey.ApplyPrivateExponent(message);
        if (BigInteger.ModPow(signature, publicKey.Exponent, publicKey.Modulus) != message)
        {
            throw new CryptographicException("signing failure");
        }

        return ModularArithmetic.ToBytes(signature, publicKey.ModulusLength);
    }
}
