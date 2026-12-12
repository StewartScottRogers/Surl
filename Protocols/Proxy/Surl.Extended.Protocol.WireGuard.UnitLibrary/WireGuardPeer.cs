using System.Net;
using System.Net.Sockets;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>One client the peer answers: its static public key, the preshared key it shares with the peer (when it has one) and the inner address it may use (when it has one).</summary>
public sealed class WireGuardPeer
{
    /// <summary>The length of every WireGuard key, in bytes.</summary>
    public const int KeyLength = 32;

    private readonly byte[] publicKey;
    private readonly byte[] presharedKey;

    /// <summary>Describes one allowed client.</summary>
    /// <param name="publicKey">The client's static public key, 32 bytes.</param>
    /// <param name="presharedKey">The preshared key, 32 bytes, or <see langword="null"/> for the whitepaper's 32 zero bytes.</param>
    /// <param name="clientAddress">The IPv4 address the client uses inside the tunnel (cryptokey routing, whitepaper section 2), or <see langword="null"/> for every address.</param>
    /// <exception cref="ArgumentException">A key is not 32 bytes, or the address is not IPv4.</exception>
    public WireGuardPeer(byte[] publicKey, byte[]? presharedKey = null, IPAddress? clientAddress = null)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        RequireKeyLength(publicKey, nameof(publicKey));
        if (presharedKey is not null)
        {
            RequireKeyLength(presharedKey, nameof(presharedKey));
        }

        if (clientAddress is not null && clientAddress.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("A client address inside the tunnel is IPv4.", nameof(clientAddress));
        }

        ClientAddress = clientAddress;
        this.publicKey = [.. publicKey];
        this.presharedKey = presharedKey is null ? new byte[KeyLength] : [.. presharedKey];
    }

    /// <summary>The client's static public key.</summary>
    public byte[] PublicKey => [.. publicKey];

    /// <summary>The inner address the client may use, or <see langword="null"/> when it may use any.</summary>
    public IPAddress? ClientAddress { get; }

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
