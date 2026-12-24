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
/// <param name="random">Where the made signing key's private scalar is drawn from; the cryptographic source when <see langword="null"/>.</param>
/// <param name="issuer">The issuer to publish; when <see langword="null"/> the origin of the first request's listener is fixed as the issuer.</param>
/// <param name="jwtIssuer">
/// The signer of JWT access tokens, which the JWK Set then publishes the key of and which a Bearer login must verify against; give
/// the same one to <paramref name="tokenEndpoint"/>. When <see langword="null"/>, the ID token signer of <paramref name="tokenEndpoint"/>
/// is the key, and without one <paramref name="random"/> makes a key for the JWK Set alone.
/// </param>
/// <param name="authorization">The authorization endpoint of the code grant; when <see langword="null"/> its path is not claimed and discovery does not name it.</param>
/// <param name="device">
/// The device authorization endpoint of the device grant; when <see langword="null"/> its path is not claimed and discovery does not name it.
/// Give <paramref name="tokenEndpoint"/> the same book of device codes.
/// </param>
public sealed class OpenIdProvider(
    ClientCredentialsTokenEndpoint tokenEndpoint,
    OAuth2TokenBook tokens,
    string tokenPath = OpenIdProvider.DefaultTokenPath,
    IProviderRandom? random = null,
    string? issuer = null,
    OAuth2JwtIssuer? jwtIssuer = null,
    OAuth2AuthorizationEndpoint? authorization = null,
    OAuth2DeviceAuthorizationEndpoint? device = null)
{
    private readonly OpenIdDocumentEndpoint documents = new(
        tokenPath,
        jwtIssuer?.SigningKey ?? tokenEndpoint.IdTokenIssuer?.SigningKey ?? new OAuth2SigningKey(random ?? new CryptographicProviderRandom()),
        tokenEndpoint.ServedGrantTypes,
        tokenEndpoint.DpopAlgorithmNames,
        authorization,
        device is not null);
    private readonly object issuerGate = new();
    private string? fixedIssuer = issuer;

    /// <summary>
    /// Gets the clients the provider authenticates, which the <c>oauth2</c> store reaches.
    /// </summary>
    public OAuth2ClientBook Clients => tokenEndpoint.Clients;

    /// <summary>
    /// Gets the tokens the provider has issued, which the <c>oauth2</c> store reaches.
    /// </summary>
    public OAuth2TokenBook Tokens => tokens;

    /// <summary>
    /// Gets the authorization codes issued, which the <c>oauth2</c> store lists, resets, snapshots and restores; <see langword="null"/> when the
    /// provider has no authorization endpoint.
    /// </summary>
    public OAuth2CodeBook? Codes => authorization?.Codes;

    /// <summary>
    /// Gets the device codes issued, which the <c>oauth2</c> store lists, approves and denies; <see langword="null"/> when the
    /// provider has no device authorization endpoint.
    /// </summary>
    public OAuth2DeviceCodeBook? Devices => device?.Devices;

    /// <summary>
    /// Gets the refresh tokens the code and device grants issued, or <see langword="null"/> when the provider issues none.
    /// </summary>
    public OAuth2RefreshTokenBook? RefreshTokens => tokenEndpoint.RefreshTokens;

    /// <summary>
    /// The challenge that answers a request bearing an expired or revoked token (RFC 6750 section 3.1): <c>invalid_token</c> with no
    /// <c>error_description</c> (ADR-0211).
    /// </summary>
    public const string InvalidTokenChallenge = "Bearer realm=\"surl\", error=\"invalid_token\"";

    /// <summary>
    /// The token endpoint's path unless another is given (ADR-0211, decision 3).
    /// </summary>
    public const string DefaultTokenPath = "/oauth2/token";

    /// <summary>
    /// Says whether the provider answers requests made to a path.
    /// </summary>
    /// <param name="path">The request path, without its query.</param>
    /// <returns><see langword="true"/> for a path the provider claims, which shadows any file or route of that path.</returns>
    public bool Claims(string path) =>
        string.Equals(path, tokenPath, StringComparison.Ordinal)
        || OpenIdDocumentEndpoint.Claims(path)
        || (authorization is not null && path == OAuth2AuthorizationEndpoint.AuthorizePath)
        || (device is not null && path == OAuth2DeviceAuthorizationEndpoint.DevicePath);

    /// <summary>
    /// Answers a request made to a claimed path.
    /// </summary>
    /// <param name="request">The request, whichever HTTP version carried it.</param>
    /// <param name="cancellationToken">Cuts the body read off.</param>
    /// <param name="listenerOrigin">
    /// The origin of the listener the request arrived on (see <see cref="ListenerOrigin"/>), which the first request fixes as the
    /// issuer unless one was given; never the request's <c>Host</c>, which a peer chooses.
    /// </param>
    /// <param name="exchangeId">The exchange of the request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The answer.</returns>
    public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken, string? listenerOrigin = null, long? exchangeId = null)
    {
        var path = PathOf(request.Target);
        var knownIssuer = FixIssuer(listenerOrigin);

        if (string.Equals(path, tokenPath, StringComparison.Ordinal))
        {
            return tokenEndpoint.AnswerAsync(request, cancellationToken, knownIssuer, SchemeOf(listenerOrigin), exchangeId);
        }

        if (device is not null && path == OAuth2DeviceAuthorizationEndpoint.DevicePath)
        {
            return device.AnswerAsync(request, cancellationToken, knownIssuer, exchangeId);
        }

        return Task.FromResult(
            authorization is not null && path == OAuth2AuthorizationEndpoint.AuthorizePath
                ? authorization.Answer(request, exchangeId)
                : documents.Answer(request, path, knownIssuer));
    }

    /// <summary>
    /// Says whether a Bearer token is one the provider issued and still honours.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <param name="principal">Who the token stands for when accepted; otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> while the book holds the token unrevoked and unexpired on the injected clock; a JWT must also carry
    /// the provider's signature, <c>typ</c> <c>at+jwt</c> and an <c>exp</c> that has not passed.
    /// </returns>
    public bool TryAcceptToken(ReadOnlySpan<byte> token, out OAuth2Principal? principal)
    {
        var text = Encoding.Latin1.GetString(token);
        var lookup = tokens.Lookup(text);
        var isHonoured = lookup.State == OAuth2TokenState.Live && (jwtIssuer is null || !IsJwtShaped(text) || jwtIssuer.IsLiveAccessToken(text));
        principal = isHonoured ? lookup.Principal : null;

        return principal is not null;
    }

    /// <summary>
    /// Says whether the book once held a token that is no longer honoured: one that expired or was revoked.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <returns><see langword="true"/> for an expired or revoked token, <see langword="false"/> for a live or an unknown one.</returns>
    public bool IsExpiredOrRevoked(ReadOnlySpan<byte> token) =>
        tokens.Check(Encoding.Latin1.GetString(token)) is OAuth2TokenState.Expired or OAuth2TokenState.Revoked;

    /// <summary>
    /// Says whether the book once held a token that has expired, as opposed to one revoked or never held.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <returns><see langword="true"/> when the clock has reached the token's expiry and it was not revoked.</returns>
    public bool IsExpired(ReadOnlySpan<byte> token) => tokens.Check(Encoding.Latin1.GetString(token)) == OAuth2TokenState.Expired;

    /// <summary>
    /// Gives the RFC 6750 section 3.1 challenge for a Bearer token that was once honoured and is no longer: one past its expiry on the
    /// injected clock, or revoked.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <returns><see cref="InvalidTokenChallenge"/>, or <see langword="null"/> for a live token or one the book never held.</returns>
    public string? ChallengeForRefusedToken(ReadOnlySpan<byte> token) => IsExpiredOrRevoked(token) ? InvalidTokenChallenge : null;

    /// <summary>
    /// Gives the DPoP key thumbprint a token is bound to (RFC 9449 section 6.1), so the resource side can require the proof to be by that key.
    /// </summary>
    /// <param name="token">The token as the client sent it, one byte per character.</param>
    /// <returns>The thumbprint, or <see langword="null"/> for an unbound or unknown token.</returns>
    public string? KeyThumbprintOf(ReadOnlySpan<byte> token) => tokens.Lookup(Encoding.Latin1.GetString(token)).KeyThumbprint;

    // The scheme the listener really used, never one a peer names; http when the listener is unknown.
    private static string SchemeOf(string? listenerOrigin)
    {
        var end = listenerOrigin?.IndexOf("://", StringComparison.Ordinal) ?? -1;

        return end < 0 ? "http" : listenerOrigin![..end];
    }

    private static bool IsJwtShaped(string token) => token.Count(character => character == '.') == 2;

    private string? FixIssuer(string? listenerOrigin)
    {
        lock (issuerGate)
        {
            return fixedIssuer ??= listenerOrigin;
        }
    }

    private static string PathOf(string target)
    {
        var query = target.IndexOf('?', StringComparison.Ordinal);

        return query < 0 ? target : target[..query];
    }
}
