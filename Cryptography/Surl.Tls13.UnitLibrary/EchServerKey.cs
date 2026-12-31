using Surl.Cryptography.Hpke;

namespace Surl.Tls13;

/// <summary>
/// One ECH configuration a server serves and the private key that opens what a client seals to it
/// (ADR-0240). A configuration of version <c>0xfe0d</c> with any RFC 9180 DHKEM can be served.
/// </summary>
public sealed class EchServerKey
{
    /// <summary>Pairs a configuration with its private key.</summary>
    /// <param name="config">The configuration, as it is offered to clients.</param>
    /// <param name="privateKey">The private key of the configuration's KEM (<see cref="HpkeKeyPair" />).</param>
    /// <exception cref="ArgumentException">
    /// The configuration is not of version <c>0xfe0d</c> with a KEM Surl implements, or the key is not one of that KEM.
    /// </exception>
    public EchServerKey(EchConfig config, ReadOnlyMemory<byte> privateKey)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Contents is null || !Enum.IsDefined((HpkeKem)config.Contents.KemId))
        {
            throw new ArgumentException("Only a version 0xfe0d configuration with a KEM of RFC 9180 can be served.", nameof(config));
        }

        Config = config;
        KeyPair = new HpkeKeyPair((HpkeKem)config.Contents.KemId, privateKey.Span);
    }

    /// <summary>The configuration, as it is offered to clients.</summary>
    public EchConfig Config { get; }

    /// <summary>The configuration's private key, with its public key.</summary>
    internal HpkeKeyPair KeyPair { get; }
}
