namespace Surl.Tls13;

/// <summary>An HpkeSymmetricCipherSuite (RFC 9849 section 4): an HPKE KDF and AEAD identifier pair (RFC 9180).</summary>
/// <param name="KdfId">The kdf_id.</param>
/// <param name="AeadId">The aead_id.</param>
public sealed record EchCipherSuite(ushort KdfId, ushort AeadId);
