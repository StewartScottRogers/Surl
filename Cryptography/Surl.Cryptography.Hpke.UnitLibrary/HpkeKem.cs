namespace Surl.Cryptography.Hpke;

/// <summary>The KEMs this library implements, valued by their RFC 9180 section 7.1 identifiers.</summary>
public enum HpkeKem : ushort
{
    /// <summary>DHKEM(P-256, HKDF-SHA256), identifier 0x0010.</summary>
    DhKemP256HkdfSha256 = 0x0010,

    /// <summary>DHKEM(P-384, HKDF-SHA384), identifier 0x0011.</summary>
    DhKemP384HkdfSha384 = 0x0011,

    /// <summary>DHKEM(P-521, HKDF-SHA512), identifier 0x0012.</summary>
    DhKemP521HkdfSha512 = 0x0012,

    /// <summary>DHKEM(X25519, HKDF-SHA256), identifier 0x0020.</summary>
    DhKemX25519HkdfSha256 = 0x0020,

    /// <summary>DHKEM(X448, HKDF-SHA512), identifier 0x0021.</summary>
    DhKemX448HkdfSha512 = 0x0021,
}
