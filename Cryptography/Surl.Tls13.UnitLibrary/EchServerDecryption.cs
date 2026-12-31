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

/// <summary>
/// What an accepted offer fixes for the second ClientHello of a HelloRetryRequest: the HPKE context,
/// which opens it too, and the cipher suite and config_id it must repeat (RFC 9849 section 7.1.1).
/// </summary>
internal sealed record EchAcceptedOffer(HpkeContext Context, EchCipherSuite CipherSuite, byte ConfigId);

/// <summary>
/// The ClientHello a handshake goes on with, its handshake message for the transcript, why it is that
/// one, and, when <see cref="EchOutcome.Accepted"/>, the offer that carried it.
/// </summary>
internal sealed record EchDecryptedClientHello(EchOutcome Outcome, ClientHello ClientHello, byte[] Message, EchAcceptedOffer? Accepted = null);

/// <summary>Opens a ClientHello's ECH offer with the server's keys (RFC 9849 sections 7.1 and 7.1.1, ADR-0240 decisions 5 and 7).</summary>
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

        var offer = ReadOuterOffer(extension);
        var aad = OuterAad(outer, message, extension, offer.Payload.Length);
        foreach (var key in keys.Where(key => Serves(key.Config.Contents!, offer)))
        {
            if (SetupContext(key, offer) is { } context && TryOpen(context, offer, aad) is { } encoded)
            {
                return Accept(encoded, outer, new EchAcceptedOffer(context, offer.CipherSuite, offer.ConfigId));
            }
        }

        return new EchDecryptedClientHello(EchOutcome.Rejected, outer, message);
    }

    /// <summary>
    /// Opens the second ClientHello after a HelloRetryRequest that followed an accepted offer, with
    /// the same HPKE context (RFC 9849 section 7.1.1).
    /// </summary>
    /// <param name="outer">The second ClientHello as it came.</param>
    /// <param name="message">Its handshake message, header included.</param>
    /// <param name="accepted">The first ClientHello's accepted offer.</param>
    /// <returns>The second inner hello.</returns>
    /// <exception cref="TlsAlertException">
    /// The extension is absent (<see cref="TlsAlert.MissingExtension"/>); it changes the cipher suite
    /// or config_id or sends an <c>enc</c> (<see cref="TlsAlert.IllegalParameter"/>); its payload does
    /// not open (<see cref="TlsAlert.DecryptError"/>); or as <see cref="Open"/> gives for a malformed
    /// extension or inner hello.
    /// </exception>
    public static EchDecryptedClientHello OpenSecond(ClientHello outer, byte[] message, EchAcceptedOffer accepted)
    {
        var extension = TlsExtensionBlock.Find(outer.Extensions, TlsExtensionType.EncryptedClientHello)
            ?? throw new TlsAlertException(
                TlsAlert.MissingExtension, "The second ClientHello drops the encrypted_client_hello that was accepted (RFC 9849 section 7.1.1).");
        var offer = ReadOuterOffer(extension);
        if (offer.CipherSuite != accepted.CipherSuite || offer.ConfigId != accepted.ConfigId || !offer.EncapsulatedKey.IsEmpty)
        {
            throw new TlsAlertException(
                TlsAlert.IllegalParameter,
                "The second ClientHello's encrypted_client_hello changes its cipher suite or config_id, or sends an enc (RFC 9849 section 7.1.1).");
        }

        var encoded = TryOpen(accepted.Context, offer, OuterAad(outer, message, extension, offer.Payload.Length))
            ?? throw new TlsAlertException(
                TlsAlert.DecryptError, "The second ClientHello's ECH payload does not open (RFC 9849 section 7.1.1).");
        return Accept(encoded, outer, accepted);
    }

    private static EchOuterClientHello ReadOuterOffer(TlsExtension extension) =>
        EchClientHelloExtension.Read(extension.Data.Span).Outer
        ?? throw new TlsAlertException(
            TlsAlert.IllegalParameter, "encrypted_client_hello of type inner arrived in the ClientHello on the wire.");

    private static EchDecryptedClientHello Accept(byte[] encoded, ClientHello outer, EchAcceptedOffer accepted)
    {
        var (inner, innerMessage) = EncodedClientHelloInner.Rebuild(encoded, outer);
        return new EchDecryptedClientHello(EchOutcome.Accepted, inner, innerMessage, accepted);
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

    /// <summary>The context <paramref name="key"/> shares with the offer's sender, or null when its enc gives none.</summary>
    private static HpkeContext? SetupContext(EchServerKey key, EchOuterClientHello offer)
    {
        if (offer.EncapsulatedKey.Length != HpkeBaseMode.KeySize)
        {
            return null;
        }

        try
        {
            return HpkeBaseMode.SetupBaseR(
                offer.EncapsulatedKey.Span,
                key.PrivateKey.Span,
                [.. "tls ech\0"u8, .. key.Config.Encoded.Span],
                (HpkeAead)offer.CipherSuite.AeadId);
        }
        catch (CryptographicException)
        {
            return null; // A low-order enc: the payload cannot be opened.
        }
    }

    /// <summary>The opened EncodedClientHelloInner, or null when <paramref name="context"/> does not open the payload.</summary>
    private static byte[]? TryOpen(HpkeContext context, EchOuterClientHello offer, byte[] aad) =>
        context.TryOpen(aad, offer.Payload.Span, out var encoded) == HpkeOpenResult.Opened ? encoded : null;
}
