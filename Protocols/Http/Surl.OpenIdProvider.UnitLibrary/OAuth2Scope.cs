namespace Surl.OpenIdProvider;

/// <summary>
/// The scope syntax of RFC 6749 section 3.3 as ADR-0211 limits it: at most 16 space-separated tokens, each of
/// <c>%x21 / %x23-5B / %x5D-7E</c>. A scope is granted as asked and never checked against a registry.
/// </summary>
internal static class OAuth2Scope
{
    private const int MaxScopeTokens = 16;

    /// <summary>
    /// Says whether a scope string is well formed.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns><see langword="true"/> for a well-formed scope.</returns>
    public static bool IsValid(string scope)
    {
        var scopeTokens = scope.Split(' ');

        return scopeTokens.Length <= MaxScopeTokens
            && scopeTokens.All(scopeToken => scopeToken.Length > 0 && scopeToken.All(IsScopeCharacter));
    }

    /// <summary>
    /// Says whether a scope asks for OpenID Connect (it holds the token <c>openid</c>).
    /// </summary>
    /// <param name="scope">The scope, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <c>openid</c> is one of its tokens.</returns>
    public static bool IncludesOpenId(string? scope) => scope is not null && scope.Split(' ').Contains("openid", StringComparer.Ordinal);

    private static bool IsScopeCharacter(char character) =>
        character is '!' or (>= '#' and <= '[') or (>= ']' and <= '~');
}
