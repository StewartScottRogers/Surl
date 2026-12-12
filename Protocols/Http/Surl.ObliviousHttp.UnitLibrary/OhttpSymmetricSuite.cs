namespace Surl.ObliviousHttp;

/// <summary>One KDF and AEAD pair a key configuration offers (RFC 9458 section 3.1), by their RFC 9180 section 7 identifiers.</summary>
/// <param name="KdfId">The HPKE KDF identifier; 0x0001 is HKDF-SHA256.</param>
/// <param name="AeadId">The HPKE AEAD identifier; 0x0001 is AES-128-GCM, 0x0003 ChaCha20-Poly1305.</param>
public sealed record OhttpSymmetricSuite(ushort KdfId, ushort AeadId);
