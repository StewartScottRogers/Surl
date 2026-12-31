namespace Surl.Tls13;

/// <summary>The outer variant of ECHClientHello (RFC 9849 section 5): the encrypted inner ClientHello and what opens it.</summary>
/// <param name="CipherSuite">The HPKE KDF and AEAD the client encrypted with.</param>
/// <param name="ConfigId">The config_id of the configuration the client used.</param>
/// <param name="EncapsulatedKey">enc: empty in the ClientHello after a HelloRetryRequest.</param>
/// <param name="Payload">The sealed EncodedClientHelloInner, one byte or more.</param>
public sealed record EchOuterClientHello(
    EchCipherSuite CipherSuite, byte ConfigId, ReadOnlyMemory<byte> EncapsulatedKey, ReadOnlyMemory<byte> Payload);
