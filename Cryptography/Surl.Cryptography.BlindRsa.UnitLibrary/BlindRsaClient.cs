using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa;

/// <summary>The client's side of RFC 9474: <c>Prepare</c> (section 4.1), <c>Blind</c> (4.2) and <c>Finalize</c> (4.4).</summary>
public static class BlindRsaClient
{
    /// <summary>Prepares a message: the identity function, or a 32-byte random prefix before the message, as the variant says.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="message">The message to be signed.</param>
    /// <param name="random">Where the prefix comes from; not read for an identity variant.</param>
    /// <returns>The prepared message (<c>input_msg</c>), which the signature is verified against.</returns>
    public static byte[] Prepare(BlindRsaVariant variant, ReadOnlySpan<byte> message, IRandomByteSource random)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(random);
        if (!variant.PrependsRandomPrefix)
        {
            return message.ToArray();
        }

        var prepared = new byte[BlindRsaVariant.MessagePrefixLength + message.Length];
        random.Fill(prepared.AsSpan(0, BlindRsaVariant.MessagePrefixLength));
        message.CopyTo(prepared.AsSpan(BlindRsaVariant.MessagePrefixLength));
        return prepared;
    }

    /// <summary>Blinds a prepared message with a fresh salt and a fresh blinding factor drawn from <paramref name="random" />.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="publicKey">The signer's public key.</param>
    /// <param name="preparedMessage">The prepared message.</param>
    /// <param name="random">Where the salt and the blinding factor come from.</param>
    /// <returns>The blinded message and the inverse to keep.</returns>
    /// <exception cref="CryptographicException">The prepared message's encoding shares a factor with the modulus ("invalid input", probability negligible for an honest key).</exception>
    public static BlindingResult Blind(BlindRsaVariant variant, BlindRsaPublicKey publicKey, ReadOnlySpan<byte> preparedMessage, IRandomByteSource random)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(publicKey);
        ArgumentNullException.ThrowIfNull(random);
        var salt = new byte[variant.SaltLength];
        random.Fill(salt);
        var encoded = ModularArithmetic.ToInteger(PssEncoding.Encode(preparedMessage, publicKey.ModulusBits - 1, salt));
        var blindingFactor = DrawBlindingFactor(publicKey, random, out var blindingInverse);
        return BlindEncoded(publicKey, encoded, blindingFactor, blindingInverse);
    }

    /// <summary>Blinds a prepared message with a chosen salt and blinding inverse: how a test reproduces an RFC 9474 Appendix A vector.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="publicKey">The signer's public key.</param>
    /// <param name="preparedMessage">The prepared message.</param>
    /// <param name="salt">The salt, of the variant's salt length.</param>
    /// <param name="blindingInverse">The inverse of the blinding factor (<c>inv</c> in the vectors), an integer from 1 to <c>n - 1</c> with an inverse modulo <c>n</c>.</param>
    /// <returns>The blinded message and the inverse.</returns>
    /// <exception cref="ArgumentException">The salt has the wrong length, or the blinding inverse is out of range or has no inverse modulo <c>n</c>.</exception>
    /// <exception cref="CryptographicException">The prepared message's encoding shares a factor with the modulus.</exception>
    public static BlindingResult Blind(BlindRsaVariant variant, BlindRsaPublicKey publicKey, ReadOnlySpan<byte> preparedMessage, ReadOnlySpan<byte> salt, BigInteger blindingInverse)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (salt.Length != variant.SaltLength)
        {
            throw new ArgumentException("The salt must be as long as the variant's salt length.", nameof(salt));
        }

        if (!ModularArithmetic.TryInvert(blindingInverse, publicKey.Modulus, out var blindingFactor))
        {
            throw new ArgumentException("The blinding inverse must be from 1 to n - 1 and coprime to n.", nameof(blindingInverse));
        }

        var encoded = ModularArithmetic.ToInteger(PssEncoding.Encode(preparedMessage, publicKey.ModulusBits - 1, salt));
        return BlindEncoded(publicKey, encoded, blindingFactor, blindingInverse);
    }

    /// <summary>Finishes the protocol: unblinds the blind signature and checks the result as a signature over <paramref name="preparedMessage" />.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="publicKey">The signer's public key.</param>
    /// <param name="preparedMessage">The prepared message.</param>
    /// <param name="blindSignature">The signer's answer, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes.</param>
    /// <param name="blindingInverse">The inverse <see cref="Blind(BlindRsaVariant, BlindRsaPublicKey, ReadOnlySpan{byte}, IRandomByteSource)" /> returned.</param>
    /// <returns>The signature, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes.</returns>
    /// <exception cref="CryptographicException">The blind signature has the wrong length ("unexpected input size") or the unblinded value is not a valid signature ("invalid signature").</exception>
    public static byte[] Finalize(BlindRsaVariant variant, BlindRsaPublicKey publicKey, ReadOnlySpan<byte> preparedMessage, ReadOnlySpan<byte> blindSignature, BigInteger blindingInverse)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (blindSignature.Length != publicKey.ModulusLength)
        {
            throw new CryptographicException("unexpected input size");
        }

        var unblinded = ModularArithmetic.ToInteger(blindSignature) * blindingInverse % publicKey.Modulus;
        var signature = ModularArithmetic.ToBytes(unblinded, publicKey.ModulusLength);
        if (!BlindRsaVerifier.Verify(variant, publicKey, preparedMessage, signature))
        {
            throw new CryptographicException("invalid signature");
        }

        return signature;
    }

    /// <summary>Steps 4 to 12 of <c>Blind</c>: checks the encoded message is coprime to <c>n</c> and multiplies it by <c>r^e</c>.</summary>
    internal static BlindingResult BlindEncoded(BlindRsaPublicKey publicKey, BigInteger encodedMessage, BigInteger blindingFactor, BigInteger blindingInverse)
    {
        if (!BigInteger.GreatestCommonDivisor(encodedMessage, publicKey.Modulus).IsOne)
        {
            throw new CryptographicException("invalid input");
        }

        var blinded = encodedMessage * BigInteger.ModPow(blindingFactor, publicKey.Exponent, publicKey.Modulus) % publicKey.Modulus;
        return new BlindingResult(ModularArithmetic.ToBytes(blinded, publicKey.ModulusLength), blindingInverse);
    }

    /// <summary>Steps 6 to 8 of <c>Blind</c> by rejection sampling: draws integers until one from 1 to <c>n - 1</c> has an inverse modulo <c>n</c>.</summary>
    internal static BigInteger DrawBlindingFactor(BlindRsaPublicKey publicKey, IRandomByteSource random, out BigInteger inverse)
    {
        var candidateBytes = new byte[publicKey.ModulusLength];
        while (true)
        {
            random.Fill(candidateBytes);
            var candidate = ModularArithmetic.ToInteger(candidateBytes);
            if (ModularArithmetic.TryInvert(candidate, publicKey.Modulus, out inverse))
            {
                return candidate;
            }
        }
    }
}
