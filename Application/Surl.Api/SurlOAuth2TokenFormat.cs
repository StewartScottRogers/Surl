namespace Surl.Api;

/// <summary>What an access token is (<c>--oauth2-token-format</c>, ADR-0211 decision 4).</summary>
public enum SurlOAuth2TokenFormat
{
    /// <summary>A random string the provider looks up; <c>opaque</c>, the default.</summary>
    Opaque,

    /// <summary>An RFC 9068 JWT signed with the provider's key; <c>jwt</c>.</summary>
    Jwt,
}
