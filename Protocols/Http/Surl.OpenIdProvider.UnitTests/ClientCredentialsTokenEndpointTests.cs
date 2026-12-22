using System.Text;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 6749 sections 2.3.1, 4.4.2, 4.4.3, 5.1 and 5.2. The request of section 4.4.2 is
/// <c>POST /token</c> with <c>Authorization: Basic czZCaGRSa3F0MzpnWDFmQmF0M2JW</c> (the user
/// <c>s6BhdRkqt3</c>, the password <c>gX1fBat3bV</c>), <c>Content-Type: application/x-www-form-urlencoded</c>
/// and the body <c>grant_type=client_credentials</c>.
/// </summary>
[TestClass]
public sealed class ClientCredentialsTokenEndpointTests
{
    private const string Rfc6749ExampleAuthorization = "Basic czZCaGRSa3F0MzpnWDFmQmF0M2JW";
    private const string FormType = "application/x-www-form-urlencoded";
    private const string Token = FixedProviderRandom.FirstThirtyTwoBytesBase64Url;

    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task AnswerAsync_Rfc6749Section442BasicExample_AnswersSection51TokenResponse()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600}""", BodyText(answer));
        Assert.AreEqual("application/json;charset=UTF-8", Field(answer, "Content-Type"));
        Assert.AreEqual("no-store", Field(answer, "Cache-Control"));
        Assert.AreEqual("no-cache", Field(answer, "Pragma"));
        Assert.IsNull(Field(answer, "WWW-Authenticate"));
        Assert.IsFalse(answer.IsRefusal);
        Assert.IsFalse(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public async Task AnswerAsync_EveryAnswer_StatesItsContentLengthSoAnHttp11ClientKnowsWhereTheBodyEnds()
    {
        var (endpoint, _) = Make();

        var success = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials"), CancellationToken.None);
        var refusal = await endpoint.AnswerAsync(Request(null, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(BodyText(success).Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(success, "Content-Length"));
        Assert.AreEqual(BodyText(refusal).Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(refusal, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_ClientIdAndSecretInTheBody_AnswersSection51TokenResponse()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(null, "grant_type=client_credentials&client_id=s6BhdRkqt3&client_secret=gX1fBat3bV"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600}""", BodyText(answer));
        Assert.AreEqual("no-store", Field(answer, "Cache-Control"));
    }

    [TestMethod]
    public async Task AnswerAsync_ScopeAsked_IsGrantedAsAskedAndRecorded()
    {
        var (endpoint, tokens) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&scope=read+write%3Aall"), CancellationToken.None);

        Assert.AreEqual($$"""{"access_token":"{{Token}}","token_type":"Bearer","expires_in":3600,"scope":"read write:all"}""", BodyText(answer));
        Assert.AreEqual(OAuth2TokenState.Live, tokens.Check(Token));
        Assert.AreEqual("read write:all", tokens.Snapshot().Tokens[0].Scope);
    }

    [TestMethod]
    public async Task AnswerAsync_SixteenScopeTokens_AreGranted()
    {
        var (endpoint, _) = Make();
        var scope = string.Join('+', Enumerable.Range(1, 16).Select(number => "s" + number));

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&scope=" + scope), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ScopeTokensAtTheEdgesOfTheScopeCharacterRanges_AreGranted()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&scope=%21+%23+%5B+%5D+%7E"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.Contains("\"scope\":\"! # [ ] ~\"", BodyText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_FormEncodedBasicUserAndPassword_AreDecodedBeforeTheyAreCompared()
    {
        var clients = new OAuth2ClientBook();
        clients.Add("my app", "p:w+1");
        var endpoint = new ClientCredentialsTokenEndpoint(clients, NewBook(), 60);
        var authorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("my+app:p%3Aw%2B1"));

        var answer = await endpoint.AnswerAsync(Request(authorization, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.Contains("\"expires_in\":60", BodyText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_LowercaseBasicSchemeAndFieldNamesAndAMediaTypeWithParameters_AreAccepted()
    {
        var (endpoint, _) = Make();
        var fields = new List<KeyValuePair<string, string>>
        {
            new("authorization", "basic czZCaGRSa3F0MzpnWDFmQmF0M2JW"),
            new("content-type", "Application/X-WWW-Form-Urlencoded; charset=UTF-8"),
        };

        var answer = await endpoint.AnswerAsync(Build("POST", fields, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_WrongSecretByBasic_Is401InvalidClientWithTheBasicChallenge()
    {
        var (endpoint, tokens) = Make();
        var authorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("s6BhdRkqt3:wrong"));

        var answer = await endpoint.AnswerAsync(Request(authorization, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.AreEqual(
            """{"error":"invalid_client","error_description":"Client authentication failed."}""",
            BodyText(answer));
        Assert.AreEqual("Basic realm=\"oauth2\"", Field(answer, "WWW-Authenticate"));
        Assert.AreEqual("no-store", Field(answer, "Cache-Control"));
        Assert.AreEqual("no-cache", Field(answer, "Pragma"));
        Assert.AreEqual("application/json;charset=UTF-8", Field(answer, "Content-Type"));
        Assert.IsEmpty(tokens.Snapshot().Tokens);
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownClientByBasic_AnswersTheSameAsAWrongSecret()
    {
        var (endpoint, _) = Make();
        var wrongSecret = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("s6BhdRkqt3:wrong"));
        var unknownClient = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("nobody:gX1fBat3bV"));

        var first = await endpoint.AnswerAsync(Request(wrongSecret, "grant_type=client_credentials"), CancellationToken.None);
        var second = await endpoint.AnswerAsync(Request(unknownClient, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(first.Status.Code, second.Status.Code);
        Assert.AreEqual(BodyText(first), BodyText(second));
    }

    [TestMethod]
    public async Task AnswerAsync_WrongSecretInTheBody_Is400InvalidClientWithNoChallenge()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(null, "grant_type=client_credentials&client_id=s6BhdRkqt3&client_secret=wrong"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_client\"", BodyText(answer));
        Assert.IsNull(Field(answer, "WWW-Authenticate"));
    }

    [TestMethod]
    public async Task AnswerAsync_UnknownClientInTheBody_Is400InvalidClient()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(null, "grant_type=client_credentials&client_id=nobody&client_secret=gX1fBat3bV"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_client\"", BodyText(answer));
    }

    [TestMethod]
    [DataRow("grant_type=client_credentials")]
    [DataRow("grant_type=client_credentials&client_id=s6BhdRkqt3")]
    [DataRow("grant_type=client_credentials&client_secret=gX1fBat3bV")]
    public async Task AnswerAsync_NoCompleteCredentials_Is400InvalidClient(string body)
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(null, body), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_client\"", BodyText(answer));
    }

    [TestMethod]
    [DataRow("Bearer abc")]
    [DataRow("Basic !!!not-base64!!!")]
    [DataRow("Basic c2Vjb25kLW5vLWNvbG9u")]
    public async Task AnswerAsync_AuthorizationThatIsNotUsableBasic_Is401InvalidClientWithTheBasicChallenge(string authorization)
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(authorization, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_client\"", BodyText(answer));
        Assert.AreEqual("Basic realm=\"oauth2\"", Field(answer, "WWW-Authenticate"));
    }

    [TestMethod]
    public async Task AnswerAsync_NoGrantType_Is400InvalidRequest()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "scope=read"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual(
            """{"error":"invalid_request","error_description":"The request is missing a parameter, repeats one, or is otherwise malformed."}""",
            BodyText(answer));
    }

    [TestMethod]
    [DataRow("password")]
    [DataRow("authorization_code")]
    [DataRow("")]
    public async Task AnswerAsync_AnotherGrantType_Is400UnsupportedGrantType(string grantType)
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=" + grantType), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual(
            """{"error":"unsupported_grant_type","error_description":"The grant type is not supported by this server."}""",
            BodyText(answer));
    }

    [TestMethod]
    [DataRow("grant_type=client_credentials&client_id=s6BhdRkqt3&client_secret=gX1fBat3bV")]
    [DataRow("grant_type=client_credentials&client_id=s6BhdRkqt3")]
    [DataRow("grant_type=client_credentials&client_secret=gX1fBat3bV")]
    public async Task AnswerAsync_BasicAndBodyCredentialsTogether_Is400InvalidRequest(string body)
    {
        var (endpoint, tokens) = Make();

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, body), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
        Assert.IsNull(Field(answer, "WWW-Authenticate"));
        Assert.IsEmpty(tokens.Snapshot().Tokens);
    }

    [TestMethod]
    [DataRow("scope=")]
    [DataRow("scope=read++write")]
    [DataRow("scope=%22quoted%22")]
    [DataRow("scope=a%5Cb")]
    [DataRow("scope=%7F")]
    [DataRow("scope=%C3%A9")]
    [DataRow("scope=a+b+c+d+e+f+g+h+i+j+k+l+m+n+o+p+q")]
    public async Task AnswerAsync_MalformedScope_Is400InvalidScope(string scopeParameter)
    {
        var (endpoint, tokens) = Make();

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&" + scopeParameter), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual(
            """{"error":"invalid_scope","error_description":"The requested scope is malformed."}""",
            BodyText(answer));
        Assert.IsEmpty(tokens.Snapshot().Tokens);
    }

    [TestMethod]
    public async Task AnswerAsync_ParameterRepeated_Is400InvalidRequest()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_TwoAuthorizationFields_Is400InvalidRequest()
    {
        var (endpoint, _) = Make();
        var fields = new List<KeyValuePair<string, string>>
        {
            new("Authorization", Rfc6749ExampleAuthorization),
            new("Authorization", Rfc6749ExampleAuthorization),
            new("Content-Type", FormType),
        };

        var answer = await endpoint.AnswerAsync(Build("POST", fields, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
        Assert.IsTrue(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public async Task AnswerAsync_GetRequest_Is400InvalidRequest()
    {
        var (endpoint, _) = Make();
        List<KeyValuePair<string, string>> fields = [new("Content-Type", FormType)];

        var answer = await endpoint.AnswerAsync(Build("GET", fields, string.Empty), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    [DataRow("application/json")]
    [DataRow(null)]
    public async Task AnswerAsync_ContentTypeThatIsNotAForm_Is400InvalidRequest(string? contentType)
    {
        var (endpoint, _) = Make();
        var fields = new List<KeyValuePair<string, string>>();
        if (contentType is not null)
        {
            fields.Add(new("Content-Type", contentType));
        }

        var answer = await endpoint.AnswerAsync(Build("POST", fields, "grant_type=client_credentials"), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_BodyOverTheLimit_Is400InvalidRequest()
    {
        var (endpoint, _) = Make();

        var answer = await endpoint.AnswerAsync(
            Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials&scope=" + new string('a', 9000)), CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    [DataRow(HttpRequestBodyDiscardOutcome.TooLarge)]
    [DataRow(HttpRequestBodyDiscardOutcome.Incomplete)]
    public async Task AnswerAsync_BodyTheServerCouldNotReadWhole_Is400InvalidRequest(HttpRequestBodyDiscardOutcome outcome)
    {
        var (endpoint, _) = Make();
        var request = Build("POST", [new("Content-Type", FormType), new("Authorization", Rfc6749ExampleAuthorization)],
            new FakeRequestBody("grant_type=client_credentials", outcome: outcome));

        var answer = await endpoint.AnswerAsync(request, CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task AnswerAsync_BodyNotAnnouncedOrNotReadable_HasNoGrantType(bool isAnnounced, bool isReadable)
    {
        var (endpoint, _) = Make();
        var request = Build("POST", [new("Content-Type", FormType), new("Authorization", Rfc6749ExampleAuthorization)],
            new FakeRequestBody("grant_type=client_credentials", isAnnounced, isReadable));

        var answer = await endpoint.AnswerAsync(request, CancellationToken.None);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.Contains("\"error\":\"invalid_request\"", BodyText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_TokenIssued_ExpiresOnTheInjectedClockAfterTheLifetimeGiven()
    {
        var clock = new ManualTimeProvider(Start);
        var tokens = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(NewClients(), tokens, 120);

        var answer = await endpoint.AnswerAsync(Request(Rfc6749ExampleAuthorization, "grant_type=client_credentials"), CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(119));
        var stateBefore = tokens.Check(Token);
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Contains("\"expires_in\":120", BodyText(answer));
        Assert.AreEqual(OAuth2TokenState.Live, stateBefore);
        Assert.AreEqual(OAuth2TokenState.Expired, tokens.Check(Token));
    }

    [TestMethod]
    public async Task AnswerAsync_ErrorBody_NamesNeitherTheClientNorTheSecret()
    {
        var (endpoint, _) = Make();
        var authorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("s6BhdRkqt3:topsecretguess"));

        var answer = await endpoint.AnswerAsync(Request(authorization, "grant_type=client_credentials"), CancellationToken.None);

        Assert.DoesNotContain("s6BhdRkqt3", BodyText(answer));
        Assert.DoesNotContain("topsecretguess", BodyText(answer));
    }

    private static OAuth2ClientBook NewClients()
    {
        var clients = new OAuth2ClientBook();
        clients.Add("s6BhdRkqt3", "gX1fBat3bV");

        return clients;
    }

    private static OAuth2TokenBook NewBook() => new(new ManualTimeProvider(Start), new FixedProviderRandom());

    private static (ClientCredentialsTokenEndpoint Endpoint, OAuth2TokenBook Tokens) Make()
    {
        var tokens = NewBook();

        return (new ClientCredentialsTokenEndpoint(NewClients(), tokens, 3600), tokens);
    }

    private static HttpRequest Request(string? authorization, string body)
    {
        var fields = new List<KeyValuePair<string, string>> { new("Content-Type", FormType) };
        if (authorization is not null)
        {
            fields.Add(new("Authorization", authorization));
        }

        return Build("POST", fields, body);
    }

    private static HttpRequest Build(string method, List<KeyValuePair<string, string>> fields, string body) =>
        Build(method, fields, new FakeRequestBody(body));

    private static HttpRequest Build(string method, List<KeyValuePair<string, string>> fields, IHttpRequestBody body) =>
        new(method, "/oauth2/token", "server.example.com", fields, body);

    private static string BodyText(HttpAnswer answer) =>
        Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static string? Field(HttpAnswer answer, string name) =>
        answer.Fields.Where(field => field.Key == name).Select(field => field.Value).SingleOrDefault();
}
