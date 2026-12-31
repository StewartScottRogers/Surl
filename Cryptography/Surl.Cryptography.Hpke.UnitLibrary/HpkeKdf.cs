namespace Surl.Cryptography.Hpke;

/// <summary>The KDFs this library implements, valued by their RFC 9180 section 7.2 identifiers.</summary>
public enum HpkeKdf : ushort
{
    /// <summary>HKDF-SHA256, identifier 0x0001.</summary>
    HkdfSha256 = 0x0001,

    /// <summary>HKDF-SHA384, identifier 0x0002.</summary>
    HkdfSha384 = 0x0002,

    /// <summary>HKDF-SHA512, identifier 0x0003.</summary>
    HkdfSha512 = 0x0003,
}
