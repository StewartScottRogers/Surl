using Surl.Cryptography.Hpke;

namespace Surl.Tls13;

/// <summary>
/// One ECH configuration a server serves and the private key that opens what a client seals to it
/// (ADR-0240). Only DHKEM(X25519, HKDF-SHA256) configurations of version <c>0xfe0d</c> can be served.
/// </summary>
public sealed class EchServerKey
{
    private const ushort X25519KemId = 0x0020;

    /// <summary>Pairs a configuration with its private key.</summary>
    /// <param name="config">The configuration, as it is offered to clients.</param>
    /// <param name="privateKey">The configuration's X25519 private key, 32 bytes.</param>
    /// <exception cref="ArgumentException">
    /// The configuration is not of version <c>0xfe0d</c> with an X25519 key, or the private key is not 32 bytes.
    /// </exception>
    public EchServerKey(EchConfig config, ReadOnlyMemory<byte> privateKey)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Contents?.KemId != X25519KemId)
        {
            throw new ArgumentException("Only a version 0xfe0d configuration with an X25519 key can be served.", nameof(config));
        }

        if (privateKey.Length != HpkeBaseMode.KeySize)
        {
            throw new ArgumentException("An X25519 private key is 32 bytes.", nameof(privateKey));
        }

        Config = config;
        PrivateKey = privateKey;
    }

    /// <summary>The configuration, as it is offered to clients.</summary>
    public EchConfig Config { get; }

    /// <summary>The configuration's X25519 private key.</summary>
    internal ReadOnlyMemory<byte> PrivateKey { get; }
}
