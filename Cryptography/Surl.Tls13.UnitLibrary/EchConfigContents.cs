namespace Surl.Tls13;

/// <summary>The ECHConfigContents of an ECHConfig of version <c>0xfe0d</c> (RFC 9849 section 4).</summary>
/// <param name="ConfigId">The config_id a client names to choose this configuration.</param>
/// <param name="KemId">The HPKE KEM of <paramref name="PublicKey"/> (RFC 9180).</param>
/// <param name="PublicKey">The HPKE public key, one byte or more.</param>
/// <param name="CipherSuites">The KDF and AEAD pairs a client may encrypt with.</param>
/// <param name="MaximumNameLength">maximum_name_length, for the client's padding.</param>
/// <param name="PublicName">public_name, each byte as one character.</param>
/// <param name="Extensions">The configuration's extensions, in their order.</param>
public sealed record EchConfigContents(
    byte ConfigId,
    ushort KemId,
    ReadOnlyMemory<byte> PublicKey,
    IReadOnlyList<EchCipherSuite> CipherSuites,
    byte MaximumNameLength,
    string PublicName,
    IReadOnlyList<EchConfigExtension> Extensions);
