namespace Surl.Extended.Protocol.WireGuard;

/// <summary>One client the peer answers: its static public key and, when it has one, the preshared key it shares with the peer.</summary>
public sealed class WireGuardPeer
{
    /// <summary>The length of every WireGuard key, in bytes.</summary>
    public const int KeyLength = 32;

    private readonly byte[] publicKey;
    private readonly byte[] presharedKey;

    /// <summary>Describes one allowed client.</summary>
    /// <param name="publicKey">The client's static public key, 32 bytes.</param>
    /// <param name="presharedKey">The preshared key, 32 bytes, or <see langword="null"/> for the whitepaper's 32 zero bytes.</param>
    /// <exception cref="ArgumentException">A key is not 32 bytes.</exception>
    public WireGuardPeer(byte[] publicKey, byte[]? presharedKey = null)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        RequireKeyLength(publicKey, nameof(publicKey));
        if (presharedKey is not null)
        {
            RequireKeyLength(presharedKey, nameof(presharedKey));
        }

        this.publicKey = [.. publicKey];
        this.presharedKey = presharedKey is null ? new byte[KeyLength] : [.. presharedKey];
    }

    /// <summary>The client's static public key.</summary>
    public byte[] PublicKey => [.. publicKey];

    /// <summary>The preshared key; 32 zero bytes when none was given.</summary>
    public byte[] PresharedKey => [.. presharedKey];

    private static void RequireKeyLength(byte[] key, string name)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException($"A WireGuard key is {KeyLength} bytes.", name);
        }
    }
}
