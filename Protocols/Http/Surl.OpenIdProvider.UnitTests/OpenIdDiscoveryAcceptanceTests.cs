using System.Text;
using System.Text.Json;
using Surl.Dpop;
using Surl.HttpServing;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>The discovery document says what the endpoints accept, in every configuration of the provider (BL-2990).</summary>
[TestClass]
public sealed class OpenIdDiscoveryAcceptanceTests
{
    private const string Origin = "https://127.0.0.1:8443";

    private static readonly string[] EveryGrantType =
    [
        "client_credentials",
        "authorization_code",
        ClientCredentialsTokenEndpoint.DeviceCodeGrantType,
        ClientCredentialsTokenEndpoint.RefreshGrantType,
    ];

    [TestMethod]
    [DataRow(false, false, false, DisplayName = "client credentials alone")]
    [DataRow(true, false, false, DisplayName = "code")]
    [DataRow(false, true, false, DisplayName = "device")]
    [DataRow(true, false, true, DisplayName = "code with refresh")]
    [DataRow(false, true, true, DisplayName = "device with refresh")]
    [DataRow(true, true, true, DisplayName = "every grant")]
    public async Task Discovery_GrantTypes_AreExactlyThoseTheTokenEndpointAccepts(bool code, bool device, bool refresh)
    {
        var provider = Make(code, device, refresh);

        var listed = Strings(await DiscoveryAsync(provider), "grant_types_supported");

        var accepted = new List<string>();
        foreach (var grantType in EveryGrantType)
        {
            if (await ErrorOfTokenRequestAsync(provider, grantType) != "unsupported_grant_type")
            {
                accepted.Add(grantType);
            }
        }

        CollectionAssert.AreEqual(accepted, listed);
        Assert.AreEqual(refresh, listed.Contains("refresh_token"));
    }

    [TestMethod]
    public async Task Discovery_ClientCredentialsAlone_NamesNothingOnlyTheOtherGrantsUse()
    {
        var document = await DiscoveryAsync(Make(code: false, device: false, refresh: false));

        CollectionAssert.AreEqual(Array.Empty<string>(), Strings(document, "response_types_supported"));
        CollectionAssert.AreEqual(new[] { "client_secret_basic", "client_secret_post" }, Strings(document, "token_endpoint_auth_methods_supported"));
        foreach (var absent in new[] { "authorization_endpoint", "response_modes_supported", "request_uri_parameter_supported", "scopes_supported", "dpop_signing_alg_values_supported" })
        {
            Assert.IsFalse(document.TryGetProperty(absent, out _), absent);
        }
    }

    [TestMethod]
    public async Task Discovery_TheCodeGrant_SaysOnlyWhatTheAuthorizationEndpointTakes()
    {
        var document = await DiscoveryAsync(Make(code: true, device: false, refresh: false));

        CollectionAssert.AreEqual(new[] { "code" }, Strings(document, "response_types_supported"));
        CollectionAssert.AreEqual(new[] { "query" }, Strings(document, "response_modes_supported"));
        Assert.IsFalse(document.GetProperty("request_uri_parameter_supported").GetBoolean());
        CollectionAssert.AreEqual(new[] { "openid", "profile", "email" }, Strings(document, "scopes_supported"));
        CollectionAssert.Contains(Strings(document, "token_endpoint_auth_methods_supported"), "none");
    }

    [TestMethod]
    public async Task Discovery_DpopOn_NamesTheProofAlgorithmsTheTokenEndpointAccepts()
    {
        var clock = Clock();
        var policy = new DpopProofPolicy([JwsAlgorithm.Ps256, JwsAlgorithm.Es256]);
        var dpop = new OAuth2DpopBinding(new DpopProofChecker(clock, policy, new DpopReplaySet()));

        var document = await DiscoveryAsync(Make(code: false, device: false, refresh: false, dpop));

        CollectionAssert.AreEqual(new[] { "ES256", "PS256" }, Strings(document, "dpop_signing_alg_values_supported"));
    }

    private static ManualTimeProvider Clock() => new(new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero));

    private static OpenIdProvider Make(bool code, bool device, bool refresh, OAuth2DpopBinding? dpop = null)
    {
        var clock = Clock();
        var random = new SeededProviderRandom(1);
        var clients = new OAuth2ClientBook();
        clients.Add("app", "secret");
        var tokens = new OAuth2TokenBook(clock, random);
        var codes = code ? new OAuth2CodeBook(clock, random) : null;
        var devices = device ? new OAuth2DeviceCodeBook(clock, random) : null;
        var endpoint = new ClientCredentialsTokenEndpoint(
            clients,
            tokens,
            60,
            codes: codes,
            idTokenIssuer: new OAuth2JwtIssuer(clock, random, new OAuth2SigningKey(random)),
            devices: devices,
            refreshTokens: refresh ? new OAuth2RefreshTokenBook(clock, random, 60) : null,
            dpop: dpop);

        return new OpenIdProvider(
            endpoint,
            tokens,
            random: random,
            authorization: codes is null ? null : new OAuth2AuthorizationEndpoint(clients, codes, new FakeUserDirectory(), clock),
            device: devices is null ? null : new OAuth2DeviceAuthorizationEndpoint(clients, devices));
    }

    private static async Task<JsonElement> DiscoveryAsync(OpenIdProvider provider)
    {
        var answer = await provider.AnswerAsync(
            new HttpRequest("GET", "/.well-known/openid-configuration", null, [], new FakeRequestBody("")), CancellationToken.None, Origin);

        return JsonDocument.Parse(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span)).RootElement;
    }

    private static async Task<string?> ErrorOfTokenRequestAsync(OpenIdProvider provider, string grantType)
    {
        var request = new HttpRequest(
            "POST",
            OpenIdProvider.DefaultTokenPath,
            null,
            [new("Content-Type", "application/x-www-form-urlencoded")],
            new FakeRequestBody("client_id=app&client_secret=secret&grant_type=" + Uri.EscapeDataString(grantType)));
        var answer = await provider.AnswerAsync(request, CancellationToken.None, Origin);
        var body = JsonDocument.Parse(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span)).RootElement;

        return body.TryGetProperty("error", out var error) ? error.GetString() : null;
    }

    private static string[] Strings(JsonElement document, string name) =>
        [.. document.GetProperty(name).EnumerateArray().Select(element => element.GetString()!)];
}
