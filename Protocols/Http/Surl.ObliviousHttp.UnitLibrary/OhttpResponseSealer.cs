using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.ObliviousHttp;

/// <summary>
/// Seals the response to one opened request (RFC 9458 section 4.4). It holds that request's HPKE receiving context and its
/// encapsulated key, so a response can only be sealed for the request it answers.
/// </summary>
public sealed class OhttpResponseSealer
{
    private static readonly byte[] ExporterContext = "message/bhttp response"u8.ToArray();

    private static readonly byte[] KeyLabel = "key"u8.ToArray();

    private static readonly byte[] NonceLabel = "nonce"u8.ToArray();

    private readonly HpkeContext context;

    private readonly byte[] enc;

    private readonly HpkeAead aead;

    internal OhttpResponseSealer(HpkeContext context, byte[] enc, HpkeAead aead)
    {
        this.context = context;
        this.enc = enc;
        this.aead = aead;
    }

    /// <summary>Writes <paramref name="response" /> as Binary HTTP and seals it.</summary>
    /// <param name="response">The response.</param>
    /// <param name="lengthKind">How the Binary HTTP message frames its lengths.</param>
    /// <param name="random">Supplies the response nonce.</param>
    /// <returns>The encapsulated response: the nonce, then the sealed message.</returns>
    /// <exception cref="ArgumentException">The response is one RFC 9292 calls invalid.</exception>
    public byte[] Seal(BinaryHttpResponse response, BinaryHttpLengthKind lengthKind, IOhttpRandom random) =>
        Seal(BinaryHttpWriter.WriteResponse(response, lengthKind), random);

    /// <summary>Seals an already encoded Binary HTTP response message.</summary>
    /// <param name="binaryHttpResponse">The message.</param>
    /// <param name="random">Supplies the response nonce, drawn from <see cref="IOhttpRandom.ResponseNonceLabel" />.</param>
    /// <returns>The encapsulated response: the nonce, then the sealed message.</returns>
    public byte[] Seal(ReadOnlySpan<byte> binaryHttpResponse, IOhttpRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        int keySize = HpkeAeadCipher.KeySize(aead);
        int nonceSize = Math.Max(HpkeAeadCipher.NonceSize, keySize);
        byte[] secret = context.Export(ExporterContext, nonceSize);
        byte[] responseNonce = new byte[nonceSize];
        random.NextBytes(IOhttpRandom.ResponseNonceLabel, responseNonce);
        byte[] pseudorandomKey = HKDF.Extract(HashAlgorithmName.SHA256, secret, [.. enc, .. responseNonce]);
        byte[] aeadKey = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, keySize, KeyLabel);
        byte[] aeadNonce = HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, HpkeAeadCipher.NonceSize, NonceLabel);
        byte[] sealedMessage = HpkeAeadCipher.Seal(aead, aeadKey, aeadNonce, [], binaryHttpResponse);
        return [.. responseNonce, .. sealedMessage];
    }
}
