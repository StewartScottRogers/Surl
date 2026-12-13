namespace Surl.Api;

/// <summary>
/// One client the WireGuard peer allows (<c>--wireguard-peer</c> and, when it has one, <c>--wireguard-preshared-key</c>, ADR-0219
/// decisions 3 and 7). A preshared key is a secret, so <see cref="ToString"/> names the public key only and no exception or log line
/// built from this type holds the preshared key.
/// </summary>
/// <param name="publicKey">The client's public key, base64 of 32 bytes (44 characters) as <c>wg pubkey</c> writes it; <c>surl</c> refuses any other text.</param>
public sealed class SurlWireGuardPeer(string publicKey)
{
    /// <summary>The client's public key, base64 of 32 bytes (44 characters).</summary>
    public string PublicKey { get; } = publicKey;

    /// <summary>
    /// The inner address the client uses, an IPv4 address (an IPv6 address is accepted once the peer serves IPv6); <see langword="null"/>,
    /// the default, allows every address. Not the peer's own <see cref="SurlServerOptions.WireGuardAddress"/>.
    /// </summary>
    public string? ClientAddress { get; init; }

    /// <summary>
    /// The client's preshared key, base64 of 32 bytes, held in memory (Surl.Api writes no file); <see langword="null"/>, the default, is
    /// 32 zero bytes as the whitepaper says. Never written to <see cref="SurlServerOptions.Log"/>, an event or an exception.
    /// </summary>
    public string? PresharedKey { get; init; }

    /// <summary>The public key, never the preshared key.</summary>
    /// <returns>The text <c>SurlWireGuardPeer(&lt;public key&gt;)</c>.</returns>
    public override string ToString() => $"SurlWireGuardPeer({PublicKey})";
}
