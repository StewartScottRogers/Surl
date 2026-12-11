namespace Surl.Jose;

/// <summary>The JWS signature algorithms this library signs and verifies (RFC 7518 section 3).</summary>
public enum JwsAlgorithm
{
    /// <summary><c>RS256</c>: RSASSA-PKCS1-v1_5 with SHA-256.</summary>
    Rs256,

    /// <summary><c>PS256</c>: RSASSA-PSS with SHA-256 and MGF1 with SHA-256.</summary>
    Ps256,

    /// <summary><c>ES256</c>: ECDSA with P-256 and SHA-256, the signature as fixed-length R then S.</summary>
    Es256,
}

/// <summary>Maps a <see cref="JwsAlgorithm" /> to its <c>alg</c> name, and its key kind.</summary>
public static class JwsAlgorithms
{
    /// <summary>The <c>alg</c> header value that names an unsecured JWS; it is always refused.</summary>
    public const string NoneName = "none";

    /// <summary>The <c>alg</c> header value of <paramref name="algorithm" />.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns><c>RS256</c>, <c>PS256</c> or <c>ES256</c>.</returns>
    public static string NameOf(this JwsAlgorithm algorithm)
    {
        return algorithm switch
        {
            JwsAlgorithm.Rs256 => "RS256",
            JwsAlgorithm.Ps256 => "PS256",
            _ => "ES256",
        };
    }

    /// <summary>The kind of key <paramref name="algorithm" /> signs with.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns>An RSA key for <c>RS256</c> and <c>PS256</c>, an EC P-256 key for <c>ES256</c>.</returns>
    public static JwkKeyType KeyTypeOf(this JwsAlgorithm algorithm)
    {
        return algorithm == JwsAlgorithm.Es256 ? JwkKeyType.EcP256 : JwkKeyType.Rsa;
    }

    /// <summary>Reads an <c>alg</c> header value, case-sensitively as RFC 7515 does.</summary>
    /// <param name="name">The header value.</param>
    /// <param name="algorithm">The algorithm, when the name is one this library supports.</param>
    /// <returns><see langword="true" /> when the name is supported.</returns>
    public static bool TryParse(string name, out JwsAlgorithm algorithm)
    {
        algorithm = name switch
        {
            "RS256" => JwsAlgorithm.Rs256,
            "PS256" => JwsAlgorithm.Ps256,
            _ => JwsAlgorithm.Es256,
        };

        return name is "RS256" or "PS256" or "ES256";
    }
}
