using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider as the HTTP server hosts it for the device grant: a confidential client <c>app</c> (secret <c>s3cret</c>) and a
/// public client <c>pub</c>, on a clock a test moves.
/// </summary>
internal sealed class DeviceFlowHarness
{
    public const string Origin = "https://127.0.0.1:8443";
    public const string BasicApp = "Basic YXBwOnMzY3JldA==";
    public const string BasicWrong = "Basic YXBwOndyb25n";
    public const string DeviceGrant = "grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code";

    public static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    public DeviceFlowHarness(bool jwtAccessTokens = false, bool signIdTokens = false, bool servesDevices = true, bool servesRefreshTokens = false)
    {
        Clients.Add("app", "s3cret");
        Clients.AddPublic("pub");
        Tokens = new OAuth2TokenBook(Clock, new FixedProviderRandom());
        Devices = new OAuth2DeviceCodeBook(Clock, new SequentialProviderRandom());
        IdIssuer = new OAuth2JwtIssuer(Clock, new FixedProviderRandom());
        Refreshes = new OAuth2RefreshTokenBook(Clock, new SequentialProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(
            Clients,
            Tokens,
            3600,
            jwtAccessTokens ? IdIssuer : null,
            idTokenIssuer: signIdTokens ? IdIssuer : null,
            devices: servesDevices ? Devices : null,
            refreshTokens: servesRefreshTokens ? Refreshes : null);
        Provider = new OpenIdProvider(
            endpoint,
            Tokens,
            jwtIssuer: jwtAccessTokens ? IdIssuer : null,
            device: servesDevices ? new OAuth2DeviceAuthorizationEndpoint(Clients, Devices) : null);
    }

    public ManualTimeProvider Clock { get; } = new(Start);

    public OAuth2ClientBook Clients { get; } = new();

    public OAuth2TokenBook Tokens { get; }

    public OAuth2DeviceCodeBook Devices { get; }

    public OAuth2RefreshTokenBook Refreshes { get; }

    public OAuth2JwtIssuer IdIssuer { get; }

    public OpenIdProvider Provider { get; }

    public Task<HttpAnswer> AskAsync(string body, string? authorization = null, string? origin = Origin, string contentType = "application/x-www-form-urlencoded") =>
        SendAsync("POST", "/oauth2/device", body, authorization, origin, contentType);

    public Task<HttpAnswer> PollAsync(string deviceCode, string? authorization = BasicApp, string extra = "", string? origin = Origin) =>
        SendAsync("POST", "/oauth2/token", $"{DeviceGrant}&device_code={deviceCode}{extra}", authorization, origin, "application/x-www-form-urlencoded");

    public Task<HttpAnswer> SendAsync(string method, string target, string body, string? authorization, string? origin, string contentType = "application/x-www-form-urlencoded")
    {
        List<KeyValuePair<string, string>> fields = [new("Content-Type", contentType)];
        if (authorization is not null)
        {
            fields.Add(new("Authorization", authorization));
        }

        return Provider.AnswerAsync(new HttpRequest(method, target, null, fields, new FakeRequestBody(body)), CancellationToken.None, origin);
    }

    /// <summary>
    /// Asks for a device code as <c>app</c> and returns its device code and user code.
    /// </summary>
    public async Task<(string DeviceCode, string UserCode)> IssueAsync(string extra = "")
    {
        var answer = await AskAsync(extra.Length == 0 ? string.Empty : extra, BasicApp);
        var json = System.Text.Json.JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement;

        return (json.GetProperty("device_code").GetString()!, json.GetProperty("user_code").GetString()!);
    }

    /// <summary>
    /// Runs the device grant to the end as <c>app</c> and returns the answer to the approved poll.
    /// </summary>
    public async Task<HttpAnswer> ApprovedPollAsync(string scope = "read write")
    {
        var (deviceCode, userCode) = await IssueAsync("scope=" + Uri.EscapeDataString(scope));
        Devices.Decide(userCode, approve: true, subject: "alice");

        return await PollAsync(deviceCode);
    }

    public Task<HttpAnswer> RefreshAsync(string refreshToken, string? authorization = BasicApp, string extra = "", string? origin = Origin) =>
        SendAsync("POST", "/oauth2/token", $"grant_type=refresh_token&refresh_token={refreshToken}{extra}", authorization, origin);

    public static string MemberOf(HttpAnswer answer, string name) =>
        System.Text.Json.JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement.GetProperty(name).GetString()!;

    public static string ErrorOf(HttpAnswer answer) =>
        System.Text.Json.JsonDocument.Parse(CodeFlowHarness.BodyText(answer)).RootElement.GetProperty("error").GetString()!;
}
