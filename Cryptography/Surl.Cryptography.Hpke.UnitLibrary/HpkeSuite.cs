namespace Surl.Cryptography.Hpke;

/// <summary>An HPKE ciphersuite (RFC 9180 section 5.1): a KEM, a KDF and an AEAD.</summary>
/// <param name="Kem">The key encapsulation mechanism.</param>
/// <param name="Kdf">The key derivation function of the key schedule.</param>
/// <param name="Aead">The AEAD that seals and opens.</param>
public sealed record HpkeSuite(HpkeKem Kem, HpkeKdf Kdf, HpkeAead Aead)
{
    /// <summary>Whether a context can be set up with the KDF and AEAD these RFC 9180 identifiers name.</summary>
    /// <param name="kdfId">A kdf_id (RFC 9180 section 7.2).</param>
    /// <param name="aeadId">An aead_id (RFC 9180 section 7.3).</param>
    /// <returns><see langword="true" /> when this library implements both.</returns>
    public static bool CanSealWith(ushort kdfId, ushort aeadId) => Enum.IsDefined((HpkeKdf)kdfId) && Enum.IsDefined((HpkeAead)aeadId);
}
