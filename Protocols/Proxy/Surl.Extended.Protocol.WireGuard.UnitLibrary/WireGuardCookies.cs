using System.Net;
using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Blake2s;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The cookie of whitepaper section 5.4.7. The peer keeps a secret that changes every <see cref="WireGuardLimits.CookieSecretLifetime"/>
/// on the injected clock; a client's cookie is <c>MAC(secret, address and port)</c>; <c>mac2</c> of a message is
/// <c>MAC(cookie, message up to and including mac1)</c>; and a cookie reply seals the cookie under
/// <c>HASH("cookie--" || the peer's public key)</c> with XChaCha20-Poly1305, the message's own <c>mac1</c> as associated data.
/// </summary>
internal sealed class WireGuardCookies
{
    private static readonly byte[] CookieLabel = Encoding.ASCII.GetBytes("cookie--");

    private readonly IWireGuardRandom random;
    private readonly byte[] sealingKey;
    private readonly Lock gate = new();
    private byte[]? secret;
    private DateTimeOffset secretMadeAt;

    /// <summary>Prepares the cookies of the peer whose static public key is <paramref name="ownPublicKey"/>.</summary>
    public WireGuardCookies(IWireGuardRandom random, ReadOnlySpan<byte> ownPublicKey)
    {
        this.random = random;
        sealingKey = Blake2s.Hash256([.. CookieLabel, .. ownPublicKey]);
    }

    /// <summary>Whether <c>mac2</c> of the 148-byte <paramref name="initiation"/> is the right one for a client at <paramref name="remote"/>.</summary>
    public bool IsMac2Right(ReadOnlySpan<byte> initiation, EndPoint remote, DateTimeOffset now)
    {
        byte[] expected = Blake2s.Mac128(CookieOf(remote, now), initiation[..WireGuardMessages.InitiationMac2Offset]);

        return CryptographicOperations.FixedTimeEquals(expected, initiation[WireGuardMessages.InitiationMac2Offset..]);
    }

    /// <summary>Builds the 64-byte type 3 message that answers the 148-byte <paramref name="initiation"/> from <paramref name="remote"/>.</summary>
    public byte[] BuildReply(ReadOnlySpan<byte> initiation, EndPoint remote, DateTimeOffset now)
    {
        byte[] nonce = new byte[WireGuardAead.ExtendedNonceLength];
        random.Fill(WireGuardRandomLabel.Cookie, nonce);
        byte[] encryptedCookie = WireGuardAead.SealExtended(sealingKey, nonce, CookieOf(remote, now), WireGuardMessages.Mac1Of(initiation));

        return WireGuardMessages.BuildCookieReply(WireGuardMessages.SenderIndexOf(initiation), nonce, encryptedCookie);
    }

    private byte[] CookieOf(EndPoint remote, DateTimeOffset now)
    {
        byte[] address = remote.Serialize().Buffer.ToArray();
        lock (gate)
        {
            if (secret is null || now - secretMadeAt >= WireGuardLimits.CookieSecretLifetime)
            {
                secret = new byte[Blake2s.Hash256Length];
                random.Fill(WireGuardRandomLabel.Cookie, secret);
                secretMadeAt = now;
            }

            return Blake2s.Mac128(secret, address);
        }
    }
}
