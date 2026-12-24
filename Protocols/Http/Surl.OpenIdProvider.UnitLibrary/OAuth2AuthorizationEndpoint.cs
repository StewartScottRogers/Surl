using System.Globalization;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The authorization endpoint of the code grant with PKCE (RFC 6749 sections 4.1.1 and 4.1.2, RFC 7636 section 4.3; ADR-0211,
/// decision 5). There is no page: the user is named by HTTP Basic, judged by an <see cref="IOAuth2UserDirectory"/>, and consent is
/// taken as given. The answer is a <c>302</c> to the client's registered <c>redirect_uri</c> with a <c>code</c> or an <c>error</c>
/// and the client's <c>state</c>.
/// </summary>
/// <remarks>
/// A request is judged in this order: the method; a <c>client_id</c> and <c>redirect_uri</c> that match a registration exactly
/// (otherwise <c>400</c> and no redirect, section 4.1.2.1); the other parameters (an error by redirect); the user (<c>401</c> with
/// a Basic challenge when no credential came, <c>access_denied</c> by redirect when the login is refused). No code, verifier or
/// password is ever echoed in an answer.
/// </remarks>
/// <param name="clients">The clients and their registered redirect URIs.</param>
/// <param name="codes">The book the code is issued into.</param>
/// <param name="users">Judges the user.</param>
/// <param name="timeProvider">The clock <c>auth_time</c> comes from.</param>
/// <param name="allowPlainChallenge">Whether <c>code_challenge_method=plain</c> is accepted, a loosening (RFC 7636 section 4.2).</param>
public sealed class OAuth2AuthorizationEndpoint(
    OAuth2ClientBook clients,
    OAuth2CodeBook codes,
    IOAuth2UserDirectory users,
    TimeProvider timeProvider,
    bool allowPlainChallenge = false)
{
    /// <summary>
    /// Gets the authorization codes the endpoint issues, which the <c>oauth2</c> store lists, resets, snapshots and restores.
    /// </summary>
    public OAuth2CodeBook Codes => codes;

    /// <summary>
    /// The authorization endpoint's path (ADR-0211, decision 2: fixed).
    /// </summary>
    public const string AuthorizePath = "/oauth2/authorize";

    private static readonly HttpStatus Found = new(302, "Found");

    /// <summary>
    /// Whether <c>code_challenge_method=plain</c> is accepted, which discovery then publishes.
    /// </summary>
    public bool AllowsPlainChallenge => allowPlainChallenge;

    /// <summary>
    /// Answers a request made to <see cref="AuthorizePath"/>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="exchangeId">The exchange of the request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The answer.</returns>
    public HttpAnswer Answer(HttpRequest request, long? exchangeId = null)
    {
        if (request.Method != "GET")
        {
            return Plain(request, HttpStatus.MethodNotAllowed, [new("Allow", "GET")]);
        }

        var parameters = OAuth2Form.Parse(QueryOf(request.Target));
        if (parameters is null || !IsRegistered(parameters))
        {
            return Plain(request, HttpStatus.BadRequest, []);
        }

        var clientId = parameters["client_id"];
        var redirectUri = parameters["redirect_uri"];
        var state = parameters.GetValueOrDefault("state");

        return FindParameterError(parameters) is { } error
            ? Redirect(request, redirectUri, state, ("error", OAuth2ErrorText.Code(error)))
            : Authenticate(request, parameters, clientId, redirectUri, state, exchangeId);
    }

    private static string QueryOf(string target)
    {
        var mark = target.IndexOf('?', StringComparison.Ordinal);

        return mark < 0 ? string.Empty : target[(mark + 1)..];
    }

    private bool IsRegistered(Dictionary<string, string> parameters) =>
        parameters.TryGetValue("client_id", out var clientId)
        && parameters.TryGetValue("redirect_uri", out var redirectUri)
        && clients.IsRegisteredRedirectUri(clientId, redirectUri);

    private OAuth2Error? FindParameterError(Dictionary<string, string> parameters)
    {
        if (parameters.GetValueOrDefault("response_type") is not { } responseType)
        {
            return OAuth2Error.InvalidRequest;
        }

        if (responseType != "code")
        {
            return OAuth2Error.UnsupportedResponseType;
        }

        if (parameters.GetValueOrDefault("scope") is { } scope && !OAuth2Scope.IsValid(scope))
        {
            return OAuth2Error.InvalidScope;
        }

        return IsChallengeAcceptable(parameters) ? null : OAuth2Error.InvalidRequest;
    }

    private bool IsChallengeAcceptable(Dictionary<string, string> parameters)
    {
        var method = parameters.GetValueOrDefault("code_challenge_method", Pkce.Plain);

        return parameters.GetValueOrDefault("code_challenge") is { } challenge
            && Pkce.IsWellFormed(challenge)
            && (method == Pkce.S256 || (method == Pkce.Plain && allowPlainChallenge));
    }

    private HttpAnswer Authenticate(HttpRequest request, Dictionary<string, string> parameters, string clientId, string redirectUri, string? state, long? exchangeId)
    {
        var authorization = request.Fields.FirstOrDefault(field => string.Equals(field.Key, "Authorization", StringComparison.OrdinalIgnoreCase)).Value;
        if (authorization is null)
        {
            return Plain(request, HttpStatus.Unauthorized, [new("WWW-Authenticate", "Basic realm=\"oauth2\"")]);
        }

        var user = BasicAuthorization.Read(authorization) is { } credentials ? users.Authenticate(credentials.UserId, credentials.Password) : null;
        if (user is null)
        {
            return Redirect(request, redirectUri, state, ("error", OAuth2ErrorText.Code(OAuth2Error.AccessDenied)));
        }

        var issued = codes.Issue(new OAuth2CodeIssue(
            clientId,
            redirectUri,
            user.Account,
            parameters.GetValueOrDefault("scope"),
            parameters["code_challenge"],
            parameters.GetValueOrDefault("code_challenge_method", Pkce.Plain),
            parameters.GetValueOrDefault("nonce"),
            timeProvider.GetUtcNow(),
            user.Claims), exchangeId);

        return Redirect(request, redirectUri, state, ("code", issued.Value));
    }

    private static HttpAnswer Redirect(HttpRequest request, string redirectUri, string? state, (string Name, string Value) result)
    {
        var query = Uri.EscapeDataString(result.Name) + "=" + Uri.EscapeDataString(result.Value);
        if (state is not null)
        {
            query += "&state=" + Uri.EscapeDataString(state);
        }

        var separator = redirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?";

        return Plain(request, Found, [new("Location", redirectUri + separator + query)]);
    }

    private static HttpAnswer Plain(HttpRequest request, HttpStatus status, List<KeyValuePair<string, string>> fields) =>
        new(
            status,
            [.. fields, new("Cache-Control", "no-store"), new("Pragma", "no-cache"), new("Content-Length", "0")],
            HttpAnswerBody.None,
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
}
