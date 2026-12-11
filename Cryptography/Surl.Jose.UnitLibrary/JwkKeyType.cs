namespace Surl.Jose;

/// <summary>The kinds of public key a <see cref="JsonWebKey" /> holds.</summary>
public enum JwkKeyType
{
    /// <summary><c>kty</c> <c>RSA</c> (RFC 7518 section 6.3), at least 2048 bits.</summary>
    Rsa,

    /// <summary><c>kty</c> <c>EC</c> with <c>crv</c> <c>P-256</c> (RFC 7518 section 6.2).</summary>
    EcP256,
}
