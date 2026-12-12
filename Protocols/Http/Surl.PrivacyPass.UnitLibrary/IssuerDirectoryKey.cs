namespace Surl.PrivacyPass;

/// <summary>One entry of an issuer directory's <c>token-keys</c> list (RFC 9578 section 4, Table 2).</summary>
/// <param name="TokenType">The <c>token-type</c>.</param>
/// <param name="TokenKey">The decoded <c>token-key</c> bytes (the SubjectPublicKeyInfo of a type 2 key).</param>
/// <param name="NotBefore">The optional <c>not-before</c> UNIX time, or null.</param>
public sealed record IssuerDirectoryKey(int TokenType, byte[] TokenKey, long? NotBefore);
