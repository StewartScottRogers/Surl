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
public sealed class ClientCredentialsTokenEndpoint(
    OAuth2ClientBook clients,
    OAuth2TokenBook tokens,
    int tokenLifetimeSeconds,
    OAuth2JwtIssuer? jwtIssuer = null)
{
    private const int MaxBodyBytes = 8192;
    private const int MaxScopeTokens = 16;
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

        var credentials = usedBasic ? ReadBasicCredentials(authorization!) : ReadBodyCredentials(form);
        if (credentials is not { } client || !clients.Authenticate(client.Id, client.Secret))
        {
            return ErrorAnswer(request, OAuth2Error.InvalidClient, challenges: usedBasic);
        }

        var scope = form.GetValueOrDefault("scope");
        if (scope is not null && !IsScope(scope))
        {
            return ErrorAnswer(request, OAuth2Error.InvalidScope, challenges: false);
        }

        if (jwtIssuer is not null && issuer is null)
        {
            return NoIssuerAnswer(request);
        }

        var token = IssueToken(client.Id, scope, issuer);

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

    private static OAuth2Error? FindRequestError(bool usedBasic, Dictionary<string, string> form)
    {
        if (usedBasic && (form.ContainsKey("client_id") || form.ContainsKey("client_secret")))
        {
            return OAuth2Error.InvalidRequest;
        }

        if (!form.TryGetValue("grant_type", out var grantType))
        {
            return OAuth2Error.InvalidRequest;
        }

        return grantType == "client_credentials" ? null : OAuth2Error.UnsupportedGrantType;
    }
    private static (string Id, string Secret)? ReadBodyCredentials(Dictionary<string, string> form) =>
        form.TryGetValue("client_id", out var id) && form.TryGetValue("client_secret", out var secret) ? (id, secret) : null;

    private static (string Id, string Secret)? ReadBasicCredentials(string authorization)
    {
        const string scheme = "Basic ";
        if (!authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var encoded = authorization[scheme.Length..].Trim();
        var decoded = new byte[encoded.Length];
        if (!Convert.TryFromBase64String(encoded, decoded, out var length))
        {
            return null;
        }
        var userPass = Encoding.UTF8.GetString(decoded, 0, length);
        var colon = userPass.IndexOf(':', StringComparison.Ordinal);

        return colon < 0 ? null : (OAuth2Form.Decode(userPass[..colon]), OAuth2Form.Decode(userPass[(colon + 1)..]));
    }

    private static bool IsScope(string scope)
    {
        var scopeTokens = scope.Split(' ');

        return scopeTokens.Length <= MaxScopeTokens
            && scopeTokens.All(scopeToken => scopeToken.Length > 0 && scopeToken.All(IsScopeCharacter));
    }

    private static bool IsScopeCharacter(char character) =>
        character is '!' or (>= '#' and <= '[') or (>= ']' and <= '~');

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
