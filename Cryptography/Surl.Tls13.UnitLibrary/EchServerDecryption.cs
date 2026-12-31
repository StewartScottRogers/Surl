using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.Tls13;

/// <summary>What became of a ClientHello's ECH offer.</summary>
internal enum EchOutcome
{
    /// <summary>No keys are served, or the hello carries no <c>encrypted_client_hello</c>.</summary>
    NotOffered,

    /// <summary>The payload opened: the handshake goes on with the ClientHelloInner.</summary>
    Accepted,

    /// <summary>Nothing opened it, GREASE included: the handshake goes on with the outer hello and offers <c>retry_configs</c>.</summary>
    Rejected,
}

/// <summary>The ClientHello a handshake goes on with, its handshake message for the transcript, and why it is that one.</summary>
internal sealed record EchDecryptedClientHello(EchOutcome Outcome, ClientHello ClientHello, byte[] Message);

/// <summary>Opens a ClientHello's ECH offer with the server's keys (RFC 9849 section 7.1, ADR-0240 decision 5).</summary>
internal static class EchServerDecryption
{
    private const ushort HkdfSha256 = 0x0001;
    private const int ExtensionHeaderLength = 4;
    private const int HandshakeHeaderLength = 4;

    /// <summary>
    /// Opens the offer of <paramref name="outer"/> with every key of its config_id that lists its
    /// cipher suite. With no keys the extension is not even read.
    /// </summary>
    /// <param name="outer">The ClientHello as it came.</param>
    /// <param name="message">Its handshake message, header included.</param>
    /// <param name="keys">The keys served.</param>
    /// <returns>The inner hello when a key opens the offer, otherwise the outer one.</returns>
    /// <exception cref="TlsAlertException">
    /// The extension is malformed or of the inner variant, or what it opens to is not a well-formed
    /// ClientHelloInner (<see cref="EncodedClientHelloInner.Rebuild"/>).
    /// </exception>
    public static EchDecryptedClientHello Open(ClientHello outer, byte[] message, IReadOnlyList<EchServerKey> keys)
    {
        var extension = TlsExtensionBlock.Find(outer.Extensions, TlsExtensionType.EncryptedClientHello);
        if (keys.Count == 0 || extension is null)
        {
            return new EchDecryptedClientHello(EchOutcome.NotOffered, outer, message);
        }

        var offer = EchClientHelloExtension.Read(extension.Data.Span).Outer
            ?? throw new TlsAlertException(
                TlsAlert.IllegalParameter, "encrypted_client_hello of type inner arrived in the ClientHello on the wire.");
        var aad = OuterAad(outer, message, extension, offer.Payload.Length);
        foreach (var key in keys.Where(key => Serves(key.Config.Contents!, offer)))
        {
            if (TryOpen(key, offer, aad) is { } encoded)
            {
                var (inner, innerMessage) = EncodedClientHelloInner.Rebuild(encoded, outer);
                return new EchDecryptedClientHello(EchOutcome.Accepted, inner, innerMessage);
            }
        }

        return new EchDecryptedClientHello(EchOutcome.Rejected, outer, message);
    }

    /// <summary>
    /// ClientHelloOuterAAD (section 5.2): the hello without its handshake header, the payload zeroed.
    /// The extensions end the message and the payload ends its extension, which places it.
    /// </summary>
    private static byte[] OuterAad(ClientHello outer, byte[] message, TlsExtension extension, int payloadLength)
    {
        var lengthAfter = outer.Extensions
            .SkipWhile(other => other != extension)
            .Skip(1)
            .Sum(other => ExtensionHeaderLength + other.Data.Length);
        var aad = message.AsSpan(HandshakeHeaderLength).ToArray();
        aad.AsSpan(aad.Length - lengthAfter - payloadLength, payloadLength).Clear();
        return aad;
    }

    private static bool Serves(EchConfigContents contents, EchOuterClientHello offer) =>
        contents.ConfigId == offer.ConfigId
        && contents.CipherSuites.Contains(offer.CipherSuite)
        && offer.CipherSuite.KdfId == HkdfSha256
        && (HpkeAead)offer.CipherSuite.AeadId is HpkeAead.Aes128Gcm or HpkeAead.ChaCha20Poly1305;

    /// <summary>The opened EncodedClientHelloInner, or null when this key does not open the offer.</summary>
    private static byte[]? TryOpen(EchServerKey key, EchOuterClientHello offer, byte[] aad)
    {
        if (offer.EncapsulatedKey.Length != HpkeBaseMode.KeySize)
        {
            return null;
        }

        HpkeContext context;
        try
        {
            context = HpkeBaseMode.SetupBaseR(
                offer.EncapsulatedKey.Span,
                key.PrivateKey.Span,
                [.. "tls ech\0"u8, .. key.Config.Encoded.Span],
                (HpkeAead)offer.CipherSuite.AeadId);
        }
        catch (CryptographicException)
        {
            return null; // A low-order enc: the payload cannot be opened.
        }

        return context.TryOpen(aad, offer.Payload.Span, out var encoded) == HpkeOpenResult.Opened ? encoded : null;
    }
}
