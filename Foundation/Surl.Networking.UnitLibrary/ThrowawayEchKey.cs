using System.Security.Cryptography;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>
/// Makes the ECH key and configuration <c>--throwaway-ech-key</c> serves (ADR-0240 decision 3): X25519, a random
/// <c>config_id</c>, HKDF-SHA256 with AES-128-GCM then ChaCha20-Poly1305, <c>maximum_name_length</c> 64, the given
/// public name and no extensions. The key is written nowhere.
/// </summary>
public static class ThrowawayEchKey
{
    private const ushort X25519KemId = 0x0020;
    private const ushort HkdfSha256 = 0x0001;
    private const byte MaximumNameLength = 64;

    /// <summary>Makes a key and its configuration.</summary>
    /// <param name="publicName">The configuration's <c>public_name</c>, at most 255 characters; the caller validates it.</param>
    /// <param name="random">The source of the private key and the <c>config_id</c>.</param>
    /// <returns>The key, whose <see cref="EchServerKey.Config"/> a client is given.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="publicName"/> is longer than 255 characters.</exception>
    public static EchServerKey Create(string publicName, RandomNumberGenerator random)
    {
        ArgumentNullException.ThrowIfNull(publicName);
        ArgumentNullException.ThrowIfNull(random);

        var privateKey = new byte[HpkeBaseMode.KeySize];
        random.GetBytes(privateKey);
        var configId = new byte[1];
        random.GetBytes(configId);
        var config = EchConfig.Create(new EchConfigContents(
            configId[0],
            X25519KemId,
            HpkeBaseMode.ComputePublicKey(privateKey),
            [new EchCipherSuite(HkdfSha256, (ushort)HpkeAead.Aes128Gcm), new EchCipherSuite(HkdfSha256, (ushort)HpkeAead.ChaCha20Poly1305)],
            MaximumNameLength,
            publicName,
            []));

        return new EchServerKey(config, privateKey);
    }
}
