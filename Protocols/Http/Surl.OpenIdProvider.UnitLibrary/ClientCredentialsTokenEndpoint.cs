using System.Buffers;
using System.Text;
using System.Text.Json;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The token endpoint's client credentials grant (RFC 6749 section 4.4; ADR-0211, decision 3). It takes a
/// parsed request and returns what to answer, and it has no transport.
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
/// Signs the ID tokens of the code grant; when <see langword="null"/>, <paramref name="jwtIssuer"/> does. One of them is needed with <paramref name="codes"/>.
/// </param>
public sealed class ClientCredentialsTokenEndpoint(
    OAuth2ClientBook clients,
    OAuth2TokenBook tokens,
    int tokenLifetimeSeconds,
    OAuth2JwtIssuer? jwtIssuer = null,
    OAuth2CodeBook? codes = null,
    OAuth2JwtIssuer? idTokenIssuer = null)
{
    private readonly AuthorizationCodeTokenGrant? codeGrant = codes is null
        ? null
        : new AuthorizationCodeTokenGrant(
            codes,
            tokens,
            jwtIssuer,
            idTokenIssuer ?? jwtIssuer ?? throw new ArgumentException("An ID token issuer is needed when codes are served.", nameof(idTokenIssuer)),
            tokenLifetimeSeconds);

    /// <summary>
    /// The signer of ID tokens when the authorization code grant is served, whose key the JWK Set must publish; otherwise <see langword="null"/>.
    /// </summary>
    internal OAuth2JwtIssuer? IdTokenIssuer => codeGrant?.IdTokenIssuer;

    private const int MaxBodyBytes = 8192;
    private const string FormContentType = "application/x-www-form-urlencoded";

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
    /// <returns>
    /// The answer: <c>200</c> with a token, a section 5.2 error, or <c>503</c> when JWT access tokens are issued and no issuer is known.
    /// </returns>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken, string? issuer = null)
    {
        var authorizations = request.Fields.Where(field => IsField(field, "Authorization")).Select(field => field.Value).ToList();
        var contentType = request.Fields.FirstOrDefault(field => IsField(field, "Content-Type")).Value;
        if (request.Method != "POST" || !IsFormContentType(contentType) || authorizations.Count > 1)
        {
            return ErrorAnswer(request, OAuth2Error.InvalidRequest, challenges: false);
        }

        var form = await ReadFormAsync(request.Body, cancellationToken);

        return form is null
            ? ErrorAnswer(request, OAuth2Error.InvalidRequest, challenges: false)
            : Answer(request, authorizations.FirstOrDefault(), form, issuer);
    }

    private static bool IsField(KeyValuePair<string, string> field, string name) =>
        string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase);

    private static bool IsFormContentType(string? contentType) =>
        contentType is not null
        && string.Equals(contentType.Split(';')[0].Trim(), FormContentType, StringComparison.OrdinalIgnoreCase);

    private static async Task<Dictionary<string, string>?> ReadFormAsync(IHttpRequestBody body, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        if (body.IsAnnounced && body.IsReadable
            && await body.CopyToAsync(buffer, cancellationToken) != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return null;
        }

        return buffer.Length > MaxBodyBytes ? null : OAuth2Form.Parse(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    private HttpAnswer Answer(HttpRequest request, string? authorization, Dictionary<string, string> form, string? issuer)
    {
        var usedBasic = authorization is not null;
        var requestError = FindRequestError(usedBasic, form);
        if (requestError is { } error)
        {
            return ErrorAnswer(request, error, challenges: false);
        }

        var isCodeGrant = form["grant_type"] == "authorization_code";
        var clientId = AuthenticateClient(authorization, form, isCodeGrant);
        if (clientId is null)
        {
            return ErrorAnswer(request, OAuth2Error.InvalidClient, challenges: usedBasic);
        }

        return isCodeGrant ? AnswerCodeGrant(request, clientId, form, issuer) : AnswerClientCredentials(request, clientId, form, issuer);
    }

    private string? AuthenticateClient(string? authorization, Dictionary<string, string> form, bool isCodeGrant)
    {
        var credentials = authorization is not null ? ReadBasicCredentials(authorization) : ReadBodyCredentials(form);
        if (credentials is { } client && clients.Authenticate(client.Id, client.Secret))
        {
            return client.Id;
        }

        var isPublicClient = isCodeGrant && authorization is null && credentials is null
            && form.TryGetValue("client_id", out var publicId) && clients.IsPublic(publicId);

        return isPublicClient ? form["client_id"] : null;
    }

    private HttpAnswer AnswerCodeGrant(HttpRequest request, string clientId, Dictionary<string, string> form, string? issuer)
    {
        var outcome = codeGrant!.Exchange(clientId, form, issuer);
        if (outcome.NeedsIssuer)
        {
            return NoIssuerAnswer(request);
        }

        if (outcome.Error is { } error)
        {
            return ErrorAnswer(request, error, challenges: false);
        }

        var token = outcome.Token!;

        return JsonAnswer(request, HttpStatus.Ok, challenges: false, writer =>
        {
            writer.WriteString("access_token", token.Value);
            writer.WriteString("token_type", "Bearer");
            writer.WriteNumber("expires_in", token.ExpiresInSeconds);
            if (token.Scope is not null)
            {
                writer.WriteString("scope", token.Scope);
            }

            if (outcome.IdToken is not null)
            {
                writer.WriteString("id_token", outcome.IdToken);
            }
        });
    }

    private HttpAnswer AnswerClientCredentials(HttpRequest request, string clientId, Dictionary<string, string> form, string? issuer)
    {
        var scope = form.GetValueOrDefault("scope");
        if (scope is not null && !OAuth2Scope.IsValid(scope))
        {
            return ErrorAnswer(request, OAuth2Error.InvalidScope, challenges: false);
        }

        if (jwtIssuer is not null && issuer is null)
        {
            return NoIssuerAnswer(request);
        }

        var token = IssueToken(clientId, scope, issuer);

        return JsonAnswer(request, HttpStatus.Ok, challenges: false, writer =>
        {
            writer.WriteString("access_token", token.Value);
            writer.WriteString("token_type", "Bearer");
            writer.WriteNumber("expires_in", token.ExpiresInSeconds);
            if (scope is not null)
            {
                writer.WriteString("scope", scope);
            }
        });
    }

    private OAuth2IssuedToken IssueToken(string clientId, string? scope, string? issuer) =>
        jwtIssuer is null
            ? tokens.Issue(clientId, clientId, scope, tokenLifetimeSeconds)
            : tokens.Seed(jwtIssuer.IssueAccessToken(issuer!, clientId, clientId, scope, tokenLifetimeSeconds), clientId, clientId, scope, tokenLifetimeSeconds);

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

        var isServed = grantType == "client_credentials" || (grantType == "authorization_code" && codeGrant is not null);

        return isServed ? null : OAuth2Error.UnsupportedGrantType;
    }

    private static (string Id, string Secret)? ReadBodyCredentials(Dictionary<string, string> form) =>
        form.TryGetValue("client_id", out var id) && form.TryGetValue("client_secret", out var secret) ? (id, secret) : null;

    private static (string Id, string Secret)? ReadBasicCredentials(string authorization) =>
        BasicAuthorization.Read(authorization) is { } credentials
            ? (OAuth2Form.Decode(credentials.UserId), OAuth2Form.Decode(credentials.Password))
            : null;

    private static HttpAnswer ErrorAnswer(HttpRequest request, OAuth2Error error, bool challenges) =>
        JsonAnswer(request, challenges ? HttpStatus.Unauthorized : HttpStatus.BadRequest, challenges, writer =>
        {
            writer.WriteString("error", OAuth2ErrorText.Code(error));
            writer.WriteString("error_description", OAuth2ErrorText.Description(error));
        });

    private static HttpAnswer JsonAnswer(HttpRequest request, HttpStatus status, bool challenges, Action<Utf8JsonWriter> writeMembers)
    {
        var json = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writeMembers(writer);
            writer.WriteEndObject();
        }

        var body = json.WrittenMemory.ToArray();
        List<KeyValuePair<string, string>> fields =
        [
            new("Content-Type", "application/json;charset=UTF-8"),
            new("Content-Length", body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("Cache-Control", "no-store"),
            new("Pragma", "no-cache"),
        ];
        if (challenges)
        {
            fields.Add(new("WWW-Authenticate", "Basic realm=\"oauth2\""));
        }

        return new HttpAnswer(
            status,
            fields,
            new HttpAnswerBody.Bytes(body),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }
}
