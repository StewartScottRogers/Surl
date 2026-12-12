using System.Text;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider as the HTTP server hosts it for the code grant: a confidential client <c>app</c> (secret <c>s3cret</c>) and a public
/// client <c>pub</c>, each with the redirect URI <see cref="RedirectUri"/>, and the user <c>alice</c> (password <c>pw</c>).
/// </summary>
internal sealed class CodeFlowHarness
{
    public const string Origin = "https://127.0.0.1:8443";
    public const string RedirectUri = "https://app.example/cb";
    public const string BasicAlice = "Basic YWxpY2U6cHc=";
    public const string BasicApp = "Basic YXBwOnMzY3JldA==";

    public static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    public CodeFlowHarness(bool allowPlain = false, bool jwtAccessTokens = false, bool withAuthorization = true, OAuth2RefreshTokenBook? refreshTokens = null, OAuth2DpopBinding? dpop = null, ManualTimeProvider? clock = null)
    {
        Clock = clock ?? Clock;
        Clients.Add("app", "s3cret");
        Clients.AddPublic("pub");
        Clients.AddRedirectUri("app", RedirectUri);
        Clients.AddRedirectUri("pub", RedirectUri);
        Tokens = new OAuth2TokenBook(Clock, new FixedProviderRandom());
        Codes = new OAuth2CodeBook(Clock, new FixedProviderRandom());
        IdIssuer = new OAuth2JwtIssuer(Clock, new FixedProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(Clients, Tokens, 3600, jwtAccessTokens ? IdIssuer : null, Codes, IdIssuer, refreshTokens: refreshTokens, dpop: dpop);
        Authorization = new OAuth2AuthorizationEndpoint(Clients, Codes, new FakeUserDirectory(), Clock, allowPlain);
        Provider = new OpenIdProvider(endpoint, Tokens, jwtIssuer: jwtAccessTokens ? IdIssuer : null, authorization: withAuthorization ? Authorization : null);
    }

    public ManualTimeProvider Clock { get; } = new(Start);

    public OAuth2ClientBook Clients { get; } = new();

    public OAuth2TokenBook Tokens { get; }

    public OAuth2CodeBook Codes { get; }

    public OAuth2JwtIssuer IdIssuer { get; }

    public OAuth2AuthorizationEndpoint Authorization { get; }

    public OpenIdProvider Provider { get; }

    public static string Query(string clientId = "app", string challenge = PkceTests.AppendixBChallenge, string extra = "")
    {
        var query = $"response_type=code&client_id={clientId}&redirect_uri={Uri.EscapeDataString(RedirectUri)}&code_challenge={challenge}&code_challenge_method=S256&state=xyz";

        return extra.Length == 0 ? query : query + "&" + extra;
    }

    public Task<HttpAnswer> AuthorizeAsync(string query, string? authorization = BasicAlice, string method = "GET", string? origin = Origin)
    {
        List<KeyValuePair<string, string>> fields = authorization is null ? [] : [new("Authorization", authorization)];

        return Provider.AnswerAsync(new HttpRequest(method, "/oauth2/authorize?" + query, null, fields, new FakeRequestBody(string.Empty)), CancellationToken.None, origin);
    }

    public async Task<string> CodeAsync(string clientId = "app", string extra = "")
    {
        var answer = await AuthorizeAsync(Query(clientId, extra: extra));

        return Parameters(answer)["code"];
    }

    public Task<HttpAnswer> ExchangeAsync(string body, string? authorization = null, string? origin = Origin, IEnumerable<KeyValuePair<string, string>>? extraFields = null)
    {
        List<KeyValuePair<string, string>> fields = [new("Content-Type", "application/x-www-form-urlencoded"), .. extraFields ?? []];
        if (authorization is not null)
        {
            fields.Add(new("Authorization", authorization));
        }

        return Provider.AnswerAsync(new HttpRequest("POST", "/oauth2/token", null, fields, new FakeRequestBody(body)), CancellationToken.None, origin);
    }

    public static string ExchangeBody(string code, string verifier = PkceTests.AppendixBVerifier, string clientId = "pub", string redirectUri = RedirectUri) =>
        $"grant_type=authorization_code&code={code}&redirect_uri={Uri.EscapeDataString(redirectUri)}&code_verifier={verifier}&client_id={clientId}";

    public static Dictionary<string, string> Parameters(HttpAnswer answer)
    {
        var location = Field(answer, "Location")!;
        var query = location[(location.IndexOf('?', StringComparison.Ordinal) + 1)..];

        return OAuth2Form.Parse(query)!;
    }

    public static string BodyText(HttpAnswer answer) =>
        Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    public static string? Field(HttpAnswer answer, string name) =>
        answer.Fields.FirstOrDefault(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
