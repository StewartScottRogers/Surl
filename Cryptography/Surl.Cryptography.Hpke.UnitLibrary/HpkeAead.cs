namespace Surl.Cryptography.Hpke;

/// <summary>The AEAD algorithms this library implements, valued by their RFC 9180 section 7.3 identifiers.</summary>
public enum HpkeAead : ushort
{
    /// <summary>AES-128-GCM, identifier 0x0001.</summary>
    Aes128Gcm = 0x0001,

    /// <summary>AES-256-GCM, identifier 0x0002.</summary>
    Aes256Gcm = 0x0002,

    /// <summary>ChaCha20-Poly1305 (RFC 8439), identifier 0x0003.</summary>
    ChaCha20Poly1305 = 0x0003,
}
