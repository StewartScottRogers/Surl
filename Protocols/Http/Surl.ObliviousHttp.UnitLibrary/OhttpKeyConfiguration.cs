namespace Surl.ObliviousHttp;

/// <summary>A single key configuration (RFC 9458 section 3.1).</summary>
/// <param name="KeyId">The 8-bit key identifier.</param>
/// <param name="KemId">The HPKE KEM identifier; 0x0020 is DHKEM(X25519, HKDF-SHA256).</param>
/// <param name="PublicKey">The HPKE public key.</param>
/// <param name="Suites">The KDF and AEAD pairs the gateway accepts, at least one.</param>
public sealed record OhttpKeyConfiguration(byte KeyId, ushort KemId, byte[] PublicKey, IReadOnlyList<OhttpSymmetricSuite> Suites);
