using System.Text;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider the HTTP server hosts (ADR-0211, decision 2): it says which paths it claims, answers a request made to one,
/// and says whether a Bearer token is one it issued and still honours. It has no transport. Endpoints added later change
/// this class and nothing in the HTTP server.
/// </summary>
/// <param name="tokenEndpoint">The token endpoint, which answers requests made to <paramref name="tokenPath"/>.</param>
/// <param name="tokens">The book the provider's tokens are issued into and checked against.</param>
/// <param name="tokenPath">The token endpoint's path.</param>
public sealed class OpenIdProvider(ClientCredentialsTokenEndpoint tokenEndpoint, OAuth2TokenBook tokens, string tokenPath = OpenIdProvider.DefaultTokenPath)
{
    /// <summary>
    /// The token endpoint's path unless another is given (ADR-0211, decision 3).
    /// </summary>
    public const string DefaultTokenPath = "/oauth2/token";

    /// <summary>
    /// Says whether the provider answers requests made to a path.
    /// </summary>
    /// <param name="path">The request path, without its query.</param>
    /// <returns><see langword="true"/> for a path the provider claims, which shadows any file or route of that path.</returns>
    public bool Claims(string path) => string.Equals(path, tokenPath, StringComparison.Ordinal);

    /// <summary>
    /// Answers a request made to a claimed path.
    /// </summary>
    /// <param name="request">The request, whichever HTTP version carried it.</param>
    /// <param name="cancellationToken">Cuts the body read off.</param>
    /// <returns>The answer.</returns>
    public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) =>
        tokenEndpoint.AnswerAsync(request, cancellationToken);

    /// <summary>
    /// Says whether a Bearer token is one the provider issued and still honours.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <param name="principal">Who the token stands for when accepted; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> while the book holds the token unrevoked and unexpired on the injected clock.</returns>
    public bool TryAcceptToken(ReadOnlySpan<byte> token, out OAuth2Principal? principal)
    {
        var lookup = tokens.Lookup(Encoding.Latin1.GetString(token));
        principal = lookup.State == OAuth2TokenState.Live ? lookup.Principal : null;

        return principal is not null;
    }

    /// <summary>
    /// Says whether the book once held a token that is no longer honoured: one that expired or was revoked.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <returns><see langword="true"/> for an expired or revoked token, <see langword="false"/> for a live or an unknown one.</returns>
    public bool IsExpiredOrRevoked(ReadOnlySpan<byte> token) =>
        tokens.Check(Encoding.Latin1.GetString(token)) is OAuth2TokenState.Expired or OAuth2TokenState.Revoked;
}
