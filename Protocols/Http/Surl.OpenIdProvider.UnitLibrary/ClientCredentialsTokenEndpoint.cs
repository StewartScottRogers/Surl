using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The token endpoint's client credentials grant (RFC 6749 section 4.4; ADR-0211, decision 3), and, when the books are given, its
/// authorization code and device code grants. It takes a parsed request and returns what to answer, and it has no transport.
/// </summary>
/// <remarks>
/// A request is judged in this order: method and content type, a body that parses without a repeated
/// parameter, one client authentication method (section 2.3.1), <c>grant_type</c>, the client's
/// credentials, then <c>scope</c>. An unknown client and a wrong secret are the same
/// <c>invalid_client</c>. Only a client that sent an <c>Authorization</c> field is answered
/// <c>401</c> with a <c>WWW-Authenticate</c> challenge (section 5.2).
/// </remarks>
/// <param name="clients">The clients that may ask for a token.</param>
/// <param name="tokens">The book the token is issued into.</param>
/// <param name="tokenLifetimeSeconds">The lifetime of a token, in whole seconds.</param>
/// <param name="jwtIssuer">
/// When given, access tokens are RFC 9068 JWTs it signs (ADR-0211, decision 7), and each is also seeded into the book so it can be
/// revoked; when <see langword="null"/>, access tokens are opaque.
/// </param>
/// <param name="codes">
/// When given, the endpoint also serves <c>grant_type=authorization_code</c> (RFC 6749 section 4.1.3, RFC 7636 section 4.6) for the
/// codes the authorization endpoint issued into this book; public clients may then authenticate with <c>client_id</c> alone.
/// </param>
/// <param name="idTokenIssuer">
/// Signs the ID tokens of the code and device grants; when <see langword="null"/>, <paramref name="jwtIssuer"/> does. One of them is
/// needed with <paramref name="codes"/>; the device grant issues no ID token when neither is given.
/// </param>
/// <param name="devices">
/// When given, the endpoint also serves <c>grant_type=urn:ietf:params:oauth:grant-type:device_code</c> (RFC 8628 section 3.4) for the
/// codes the device authorization endpoint issued into this book; public clients may then authenticate with <c>client_id</c> alone.
/// </param>
/// <param name="refreshTokens">
/// When given, the code and device grants also issue a refresh token into this book, and the endpoint serves <c>grant_type=refresh_token</c>
/// (RFC 6749 section 6); public clients may then authenticate with <c>client_id</c> alone. Client credentials tokens get none (section 4.4.3).
/// </param>
/// <param name="dpop">
/// When given, a request with one valid <c>DPoP</c> proof (RFC 9449 section 5) is answered with <c>token_type</c> <c>DPoP</c>, tokens
/// bound to the proof's key (a public client's refresh token too), and a refused proof is <c>invalid_dpop_proof</c> or
/// <c>use_dpop_nonce</c>; a request with no proof gets a Bearer token. When <see langword="null"/> the <c>DPoP</c> header is ignored.
/// </param>
public sealed class ClientCredentialsTokenEndpoint(
    OAuth2ClientBook clients,
    OAuth2TokenBook tokens,
    int tokenLifetimeSeconds,
    OAuth2JwtIssuer? jwtIssuer = null,
    OAuth2CodeBook? codes = null,
    OAuth2JwtIssuer? idTokenIssuer = null,
    OAuth2DeviceCodeBook? devices = null,
    OAuth2RefreshTokenBook? refreshTokens = null,
    OAuth2DpopBinding? dpop = null)
{
    /// <summary>
    /// The <c>grant_type</c> of a device code poll (RFC 8628 section 3.4).
    /// </summary>
    public const string DeviceCodeGrantType = "urn:ietf:params:oauth:grant-type:device_code";

    /// <summary>
    /// The <c>grant_type</c> of a refresh request (RFC 6749 section 6).
    /// </summary>
    public const string RefreshGrantType = "refresh_token";

    private readonly OAuth2ClientAuthenticator authenticator = new(clients);

    private readonly AuthorizationCodeTokenGrant? codeGrant = codes is null
        ? null
        : new AuthorizationCodeTokenGrant(
            codes,
            tokens,
            jwtIssuer,
            idTokenIssuer ?? jwtIssuer ?? throw new ArgumentException("An ID token issuer is needed when codes are served.", nameof(idTokenIssuer)),
            tokenLifetimeSeconds,
            refreshTokens);

    private readonly DeviceCodeTokenGrant? deviceGrant = devices is null
        ? null
        : new DeviceCodeTokenGrant(devices, tokens, jwtIssuer, idTokenIssuer ?? jwtIssuer, tokenLifetimeSeconds, refreshTokens);

    private readonly RefreshTokenGrant? refreshGrant = refreshTokens is null
        ? null
        : new RefreshTokenGrant(refreshTokens, tokens, jwtIssuer, tokenLifetimeSeconds);

    /// <summary>
    /// The signer of ID tokens when the authorization code grant is served, whose key the JWK Set must publish; otherwise <see langword="null"/>.
    /// </summary>
    internal OAuth2JwtIssuer? IdTokenIssuer => codeGrant?.IdTokenIssuer;

    /// <summary>
    /// The <c>grant_type</c> values the endpoint does not answer <c>unsupported_grant_type</c>, which discovery publishes.
    /// </summary>
    internal string[] ServedGrantTypes =>
        [.. new[] { "client_credentials", "authorization_code", DeviceCodeGrantType, RefreshGrantType }.Where(IsServed)];

    /// <summary>
    /// The signature algorithms a DPoP proof may use, or <see langword="null"/> when the <c>DPoP</c> header is ignored.
    /// </summary>
    internal IReadOnlyList<string>? DpopAlgorithmNames => dpop?.AlgorithmNames;

    /// <summary>
    /// Gets the refresh tokens the code and device grants issue, or <see langword="null"/> when the endpoint serves none.
    /// </summary>
    public OAuth2RefreshTokenBook? RefreshTokens => refreshTokens;

    /// <summary>
    /// Gets the clients that may ask for a token, which the <c>oauth2</c> store adds to, removes from and resets.
    /// </summary>
    public OAuth2ClientBook Clients => clients;

    /// <summary>
    /// Answers a request made to the token path.
    /// </summary>
    /// <param name="request">The request, whichever HTTP version carried it.</param>
    /// <param name="cancellationToken">Cuts the body read off.</param>
    /// <param name="issuer">The issuer a JWT access token names; needed only when JWT access tokens are issued.</param>
    /// <param name="scheme">The scheme of the listener the request arrived on, which a DPoP proof's <c>htu</c> must match; <c>http</c> when not given.</param>
    /// <param name="exchangeId">The exchange of the request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>
    /// The answer: <c>200</c> with a token, a section 5.2 error, or <c>503</c> when JWT access tokens are issued and no issuer is known.
    /// </returns>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken, string? issuer = null, string scheme = "http", long? exchangeId = null)
    {
        var read = await OAuth2FormRequest.ReadAsync(request, cancellationToken);

        return read is null
            ? OAuth2Answers.Error(request, OAuth2Error.InvalidRequest, challenges: false)
            : Answer(request, read.Authorization, read.Form, issuer, scheme, exchangeId);
    }

    private HttpAnswer Answer(HttpRequest request, string? authorization, Dictionary<string, string> form, string? issuer, string scheme, long? exchangeId)
    {
        var usedBasic = authorization is not null;
        var requestError = FindRequestError(usedBasic, form);
        if (requestError is { } error)
        {
            return OAuth2Answers.Error(request, error, challenges: false);
        }

        var grantType = form["grant_type"];
        var clientId = authenticator.Authenticate(authorization, form, allowPublic: grantType != "client_credentials");
        if (clientId is null)
        {
            return OAuth2Answers.Error(request, OAuth2Error.InvalidClient, challenges: usedBasic);
        }

        var proof = dpop?.Judge(request, scheme) ?? OAuth2DpopOutcome.NoProof;
        if (proof.Error is { } proofError)
        {
            return OAuth2Answers.Error(request, proofError, challenges: false, proof.Nonce);
        }

        // A public client's refresh token is bound to the key (RFC 9449 section 5); a confidential client's is not.
        var keys = new DpopTokenKeys(proof.Thumbprint, clients.IsPublic(clientId) ? proof.Thumbprint : null);

        var answer = grantType switch
        {
            "authorization_code" => AnswerGrant(request, codeGrant!.Exchange(clientId, form, issuer, keys, exchangeId)),
            DeviceCodeGrantType => AnswerGrant(request, deviceGrant!.Exchange(clientId, form, issuer, keys, exchangeId)),
            RefreshGrantType => AnswerGrant(request, refreshGrant!.Exchange(clientId, form, issuer, keys, exchangeId)),
            _ => AnswerClientCredentials(request, clientId, form, issuer, keys.Access, exchangeId),
        };

        // A token was issued bound to the proof's key (RFC 9449 section 5): tell whoever watches, naming the key and never the token.
        if (proof.Thumbprint is { } thumbprint && answer.Status == HttpStatus.Ok)
        {
            dpop!.PublishTokenBound(request, thumbprint, exchangeId);
        }

        return answer;
    }

    private static HttpAnswer AnswerGrant(HttpRequest request, AuthorizationCodeOutcome outcome)
    {
        if (outcome.NeedsIssuer)
        {
            return NoIssuerAnswer(request);
        }

        if (outcome.Error is { } error)
        {
            return OAuth2Answers.Error(request, error, challenges: false);
        }

        var token = outcome.Token!;

        return OAuth2Answers.Json(request, HttpStatus.Ok, challenges: false, writer =>
        {
            writer.WriteString("access_token", token.Value);
            writer.WriteString("token_type", TokenTypeOf(token));
            writer.WriteNumber("expires_in", token.ExpiresInSeconds);
            if (token.Scope is not null)
            {
                writer.WriteString("scope", token.Scope);
            }

            if (outcome.IdToken is not null)
            {
                writer.WriteString("id_token", outcome.IdToken);
            }

            if (outcome.RefreshToken is not null)
            {
                writer.WriteString("refresh_token", outcome.RefreshToken);
            }
        });
    }

    private HttpAnswer AnswerClientCredentials(HttpRequest request, string clientId, Dictionary<string, string> form, string? issuer, string? keyThumbprint, long? exchangeId)
    {
        var scope = form.GetValueOrDefault("scope");
        if (scope is not null && !OAuth2Scope.IsValid(scope))
        {
            return OAuth2Answers.Error(request, OAuth2Error.InvalidScope, challenges: false);
        }

        if (jwtIssuer is not null && issuer is null)
        {
            return NoIssuerAnswer(request);
        }

        var token = IssueToken(clientId, scope, issuer, keyThumbprint, exchangeId);

        return OAuth2Answers.Json(request, HttpStatus.Ok, challenges: false, writer =>
        {
            writer.WriteString("access_token", token.Value);
            writer.WriteString("token_type", TokenTypeOf(token));
            writer.WriteNumber("expires_in", token.ExpiresInSeconds);
            if (scope is not null)
            {
                writer.WriteString("scope", scope);
            }
        });
    }

    // RFC 9449 section 5: token_type DPoP signals that the access token was bound to the proof's key.
    private static string TokenTypeOf(OAuth2IssuedToken token) => token.KeyThumbprint is null ? "Bearer" : "DPoP";

    private OAuth2IssuedToken IssueToken(string clientId, string? scope, string? issuer, string? keyThumbprint, long? exchangeId) =>
        jwtIssuer is null
            ? tokens.Issue(clientId, clientId, scope, tokenLifetimeSeconds, keyThumbprint, exchangeId)
            : tokens.Seed(
                jwtIssuer.IssueAccessToken(issuer!, clientId, clientId, scope, tokenLifetimeSeconds, keyThumbprint),
                clientId, clientId, scope, tokenLifetimeSeconds, keyThumbprint, exchangeId);

    private static HttpAnswer NoIssuerAnswer(HttpRequest request) =>
        new(
            HttpStatus.ServiceUnavailable,
            [new("Cache-Control", "no-store")],
            HttpAnswerBody.None,
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);

    private OAuth2Error? FindRequestError(bool usedBasic, Dictionary<string, string> form)
    {
        if (usedBasic && (form.ContainsKey("client_id") || form.ContainsKey("client_secret")))
        {
            return OAuth2Error.InvalidRequest;
        }

        if (!form.TryGetValue("grant_type", out var grantType))
        {
            return OAuth2Error.InvalidRequest;
        }

        return IsServed(grantType) ? null : OAuth2Error.UnsupportedGrantType;
    }

    private bool IsServed(string grantType) => grantType switch
    {
        "client_credentials" => true,
        "authorization_code" => codeGrant is not null,
        DeviceCodeGrantType => deviceGrant is not null,
        RefreshGrantType => refreshGrant is not null,
        _ => false,
    };
}
