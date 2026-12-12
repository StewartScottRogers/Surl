using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The Oblivious DoH client side, written here from RFC 9230 section 6.2's steps (encrypt_query_body, derive_secrets,
/// decrypt_response_body) with a hand-written HKDF over HMAC-SHA256 (RFC 5869), so the target is judged by the RFC
/// and not by its own code.
/// </summary>
internal static class ObliviousDohTestClient
{
    /// <summary>RFC 7748 section 6.1, Alice's private key: the target's.</summary>
    internal static readonly byte[] TargetPrivateKey = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");

    /// <summary>RFC 7748 section 6.1, Alice's public key.</summary>
    internal static readonly byte[] TargetPublicKey = Convert.FromHexString("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a");

    /// <summary>RFC 7748 section 6.1, Bob's private key: the client's ephemeral key.</summary>
    internal static readonly byte[] EphemeralPrivateKey = Convert.FromHexString("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");

    /// <summary>A query for a.test, type A, class IN, ID 0x1234, RD set, written by hand from RFC 1035 section 4.1.</summary>
    internal static readonly byte[] QueryBytes = Convert.FromHexString("123401000001000000000000" + "0161047465737400" + "00010001");

    /// <summary>The plaintext structure of section 6.1: dns_message and padding, each with a two-byte length.</summary>
    internal static byte[] Plaintext(byte[] dnsMessage, byte[] padding) =>
        [(byte)(dnsMessage.Length >> 8), (byte)dnsMessage.Length, .. dnsMessage, (byte)(padding.Length >> 8), (byte)padding.Length, .. padding];

    /// <summary>encrypt_query_body: a whole query message body and the context the response is opened with.</summary>
    internal static byte[] SealQuery(byte[] keyId, byte[] plaintext, out HpkeContext context, byte messageType = 0x01)
    {
        context = HpkeBaseMode.SetupBaseS(TargetPublicKey, "odoh query"u8, HpkeAead.Aes128Gcm, EphemeralPrivateKey, out byte[] enc);
        byte[] aad = [0x01, (byte)(keyId.Length >> 8), (byte)keyId.Length, .. keyId];
        byte[] encrypted = [.. enc, .. context.Seal(aad, plaintext)];
        return new ObliviousDohMessage(messageType, keyId, encrypted).Write();
    }

    /// <summary>decrypt_response_body: the padded plaintext of a response message, or null when it does not open.</summary>
    internal static byte[]? OpenResponse(byte[] responseBody, HpkeContext context, byte[] queryPlaintext)
    {
        Assert.IsTrue(ObliviousDohMessage.TryRead(responseBody, out ObliviousDohMessage message));
        Assert.AreEqual(ObliviousDohMessage.ResponseType, message.MessageType);
        (byte[] key, byte[] nonce) = DeriveSecrets(context, queryPlaintext, message.KeyId);
        byte[] aad = [0x02, (byte)(message.KeyId.Length >> 8), (byte)message.KeyId.Length, .. message.KeyId];
        byte[] ciphertext = message.EncryptedMessage[..^16];
        byte[] plaintext = new byte[ciphertext.Length];
        using AesGcm aes = new(key, 16);
        try
        {
            aes.Decrypt(nonce, ciphertext, message.EncryptedMessage[^16..], plaintext, aad);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }

        return plaintext;
    }

    /// <summary>derive_secrets: the AEAD key and nonce of a response.</summary>
    internal static (byte[] Key, byte[] Nonce) DeriveSecrets(HpkeContext context, byte[] queryPlaintext, byte[] responseNonce)
    {
        byte[] secret = context.Export("odoh response"u8, 16);
        byte[] salt = [.. queryPlaintext, (byte)(responseNonce.Length >> 8), (byte)responseNonce.Length, .. responseNonce];
        byte[] pseudorandomKey = HMACSHA256.HashData(salt, secret);
        return (Expand(pseudorandomKey, "odoh key"u8.ToArray(), 16), Expand(pseudorandomKey, "odoh nonce"u8.ToArray(), 12));
    }

    /// <summary>HKDF-Expand (RFC 5869 section 2.3) with HMAC-SHA256, for a length up to 32.</summary>
    internal static byte[] Expand(byte[] pseudorandomKey, byte[] info, int length) =>
        HMACSHA256.HashData(pseudorandomKey, (byte[])[.. info, 0x01])[..length];

    /// <summary>HKDF-Extract (RFC 5869 section 2.2) with HMAC-SHA256; an empty salt is 32 zero bytes.</summary>
    internal static byte[] Extract(byte[] salt, byte[] inputKeyMaterial) =>
        HMACSHA256.HashData(salt.Length == 0 ? new byte[32] : salt, inputKeyMaterial);
}
