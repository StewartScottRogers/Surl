namespace Surl.Cli;

/// <summary>What <c>--oauth2-token-format</c> makes the provider's access tokens (ADR-0211 decision 4).</summary>
public enum OAuth2TokenFormat
{
    /// <summary>Random strings the token book looks up; the default.</summary>
    Opaque,

    /// <summary>RFC 9068 JWTs signed with the provider's key.</summary>
    Jwt,
}
