using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Surl.HttpServing;
using Surl.Jose;
using Surl.Protocol.Abstractions;

namespace Surl.OpenIdProvider;

/// <summary>
/// The discovery document (OpenID Connect Discovery 1.0 section 3, RFC 8414 section 2) and the JWK Set (RFC 7517 section 5),
/// with the headers ADR-0211 decision 7 fixes.
/// </summary>
[TestClass]
public sealed class OpenIdDocumentTests
{
    private const string Origin = "https://127.0.0.1:8443";

    [TestMethod]
    public async Task Discovery_HoldsEveryRequiredMember_AndItsEndpointsResolveOnTheSameListener()
    {
        var document = await GetJsonAsync(Make(), "/.well-known/openid-configuration", Origin);

        Assert.AreEqual(Origin, document.GetProperty("issuer").GetString());
        Assert.AreEqual(Origin + "/oauth2/token", document.GetProperty("token_endpoint").GetString());
        Assert.AreEqual(Origin + "/oauth2/jwks", document.GetProperty("jwks_uri").GetString());
        CollectionAssert.AreEqual(Array.Empty<string>(), Strings(document, "response_types_supported"));
        CollectionAssert.AreEqual(new[] { "public" }, Strings(document, "subject_types_supported"));
        CollectionAssert.AreEqual(new[] { "ES256" }, Strings(document, "id_token_signing_alg_values_supported"));
        CollectionAssert.AreEqual(new[] { "client_credentials" }, Strings(document, "grant_types_supported"));
        CollectionAssert.AreEqual(new[] { "client_secret_basic", "client_secret_post" }, Strings(document, "token_endpoint_auth_methods_supported"));
        Assert.IsFalse(document.TryGetProperty("authorization_endpoint", out _));
        Assert.IsTrue(Make().Claims(new Uri(document.GetProperty("token_endpoint").GetString()!).AbsolutePath));
        Assert.IsTrue(Make().Claims(new Uri(document.GetProperty("jwks_uri").GetString()!).AbsolutePath));
    }

    [TestMethod]
    public async Task Discovery_AChosenTokenPath_IsNamedAsTheTokenEndpoint()
    {
        var provider = Make(tokenPath: "/t");

        var document = await GetJsonAsync(provider, "/.well-known/openid-configuration", Origin);

        Assert.AreEqual(Origin + "/t", document.GetProperty("token_endpoint").GetString());
    }

    [TestMethod]
    public async Task AuthorizationServerMetadata_IsTheSameDocumentAsOpenIdConfiguration()
    {
        var provider = Make();

        var openId = await AnswerTextAsync(provider, "GET", "/.well-known/openid-configuration", Origin);
        var metadata = await AnswerTextAsync(provider, "GET", "/.well-known/oauth-authorization-server", Origin);

        Assert.AreEqual(openId, metadata);
    }

    [TestMethod]
    public async Task JwkSet_HoldsTheOnePublicSigningKeyAndNoPrivateMember()
    {
        var set = await GetJsonAsync(Make(), "/oauth2/jwks", Origin);

        var keys = set.GetProperty("keys").EnumerateArray().ToList();
        Assert.AreEqual(1, keys.Count);
        var key = keys[0];
        Assert.AreEqual("EC", key.GetProperty("kty").GetString());
        Assert.AreEqual("P-256", key.GetProperty("crv").GetString());
        Assert.AreEqual("sig", key.GetProperty("use").GetString());
        Assert.AreEqual("ES256", key.GetProperty("alg").GetString());
        foreach (var privateMember in new[] { "d", "p", "q", "dp", "dq", "qi" })
        {
            Assert.IsFalse(key.TryGetProperty(privateMember, out _), privateMember);
        }

        Assert.IsTrue(JsonWebKey.TryParse(key.GetRawText(), out var parsed));
        Assert.AreEqual(parsed!.Thumbprint(), key.GetProperty("kid").GetString());
    }

    [TestMethod]
    public async Task JwkSet_TheSameSeed_GivesTheSameSet_AndAnotherSeedAnotherKey()
    {
        var first = await AnswerTextAsync(Make(new SeededProviderRandom(5)), "GET", "/oauth2/jwks", Origin);
        var again = await AnswerTextAsync(Make(new SeededProviderRandom(5)), "GET", "/oauth2/jwks", Origin);
        var other = await AnswerTextAsync(Make(new SeededProviderRandom(6)), "GET", "/oauth2/jwks", Origin);

        Assert.AreEqual(first, again);
        Assert.AreNotEqual(first, other);
    }

    [TestMethod]
    public async Task JwkSet_AFixedScalar_GivesAKeyOnTheCurve()
    {
        var set = await GetJsonAsync(Make(), "/oauth2/jwks", Origin);

        var key = set.GetProperty("keys")[0];
        Assert.IsTrue(P256PublicPoint.IsOnCurve(Convert.FromBase64String(Pad(key.GetProperty("x").GetString()!)), Convert.FromBase64String(Pad(key.GetProperty("y").GetString()!))));
    }

    [TestMethod]
    [DataRow("/.well-known/openid-configuration")]
    [DataRow("/.well-known/oauth-authorization-server")]
    [DataRow("/oauth2/jwks")]
    public async Task Documents_AreApplicationJsonAndNotStored(string path)
    {
        var answer = await AnswerAsync(Make(), "GET", path, Origin);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual("application/json", Field(answer, "Content-Type"));
        Assert.AreEqual("no-store", Field(answer, "Cache-Control"));
    }

    [TestMethod]
    public async Task Documents_EveryAnswer_StatesItsContentLength()
    {
        var document = await AnswerAsync(Make(), "GET", "/oauth2/jwks", Origin);
        var refusal = await AnswerAsync(Make(), "POST", "/oauth2/jwks", Origin);

        Assert.AreEqual(((HttpAnswerBody.Bytes)document.Body).Content.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Field(document, "Content-Length"));
        Assert.AreEqual("0", Field(refusal, "Content-Length"));
    }

    [TestMethod]
    public async Task Documents_AQueryOnTheTarget_IsIgnored()
    {
        var answer = await AnswerAsync(Make(), "GET", "/oauth2/jwks?x=1", Origin);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task Documents_AnotherMethod_IsRefusedWithAllowGet()
    {
        var answer = await AnswerAsync(Make(), "POST", "/oauth2/jwks", Origin);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("GET", Field(answer, "Allow"));
        Assert.AreEqual("no-store", Field(answer, "Cache-Control"));
    }

    [TestMethod]
    public async Task Documents_WithNoIssuerKnown_AreUnavailable()
    {
        var answer = await AnswerAsync(Make(), "GET", "/oauth2/jwks", null);

        Assert.AreEqual(503, answer.Status.Code);
    }

    [TestMethod]
    public async Task Issuer_IsFixedAtTheFirstRequest()
    {
        var provider = Make();

        await AnswerAsync(provider, "GET", "/oauth2/jwks", Origin);
        var document = await GetJsonAsync(provider, "/.well-known/openid-configuration", "http://127.0.0.1:1");

        Assert.AreEqual(Origin, document.GetProperty("issuer").GetString());
    }

    [TestMethod]
    public async Task Issuer_AChosenOne_BeatsTheListener()
    {
        var provider = Make(issuer: "https://idp.example");

        var document = await GetJsonAsync(provider, "/.well-known/openid-configuration", Origin);

        Assert.AreEqual("https://idp.example", document.GetProperty("issuer").GetString());
    }

    [TestMethod]
    public async Task TokenPath_StillGoesToTheTokenEndpoint()
    {
        var answer = await AnswerAsync(Make(), "GET", "/oauth2/token", Origin);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public void Claims_TheThreeDocumentPaths_AreTrue()
    {
        var provider = Make();

        Assert.IsTrue(provider.Claims("/.well-known/openid-configuration"));
        Assert.IsTrue(provider.Claims("/.well-known/oauth-authorization-server"));
        Assert.IsTrue(provider.Claims("/oauth2/jwks"));
        Assert.IsFalse(provider.Claims("/oauth2/jwks/"));
    }

    [TestMethod]
    public void ListenerOrigin_AnIpEndPoint_NamesTheLocalAddressAndPort()
    {
        Assert.AreEqual("https://127.0.0.1:8443", ListenerOrigin.Of(Context("https", "0.0.0.0", 0, new IPEndPoint(IPAddress.Loopback, 8443))));
        Assert.AreEqual("http://[::1]:80", ListenerOrigin.Of(Context("http", "::", 80, new IPEndPoint(IPAddress.IPv6Loopback, 80))));
    }

    [TestMethod]
    public void ListenerOrigin_NoIpEndPoint_NamesTheListenUrl()
    {
        Assert.AreEqual("http://localhost:9000", ListenerOrigin.Of(Context("http", "localhost", 0, new UnixDomainSocketEndPoint("/tmp/s"), 9000)));
        Assert.AreEqual("http://localhost:81", ListenerOrigin.Of(Context("http", "localhost", 81, new UnixDomainSocketEndPoint("/tmp/s"))));
    }

    private static ExchangeContext Context(string scheme, string host, int port, EndPoint local, int? boundPort = null) =>
        new(1, new ListenUrl(scheme, host, port) { BoundPort = boundPort }, local, new IPEndPoint(IPAddress.Loopback, 1), null!, TimeProvider.System, CancellationToken.None);

    private static string Pad(string base64Url)
    {
        var base64 = base64Url.Replace('-', '+').Replace('_', '/');

        return base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
    }

    private static string[] Strings(JsonElement document, string name) =>
        [.. document.GetProperty(name).EnumerateArray().Select(element => element.GetString()!)];

    private static string? Field(HttpAnswer answer, string name) =>
        answer.Fields.FirstOrDefault(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static async Task<JsonElement> GetJsonAsync(OpenIdProvider provider, string path, string? origin) =>
        JsonDocument.Parse(await AnswerTextAsync(provider, "GET", path, origin)).RootElement;

    private static async Task<string> AnswerTextAsync(OpenIdProvider provider, string method, string path, string? origin) =>
        Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)(await AnswerAsync(provider, method, path, origin)).Body).Content.Span);

    private static Task<HttpAnswer> AnswerAsync(OpenIdProvider provider, string method, string path, string? origin) =>
        provider.AnswerAsync(new HttpRequest(method, path, null, [], new FakeRequestBody("")), CancellationToken.None, origin);

    private static OpenIdProvider Make(IProviderRandom? random = null, string tokenPath = OpenIdProvider.DefaultTokenPath, string? issuer = null)
    {
        var tokens = new OAuth2TokenBook(new ManualTimeProvider(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero)), new FixedProviderRandom());

        return new OpenIdProvider(new ClientCredentialsTokenEndpoint(new OAuth2ClientBook(), tokens, 60), tokens, tokenPath, random ?? new FixedProviderRandom(), issuer);
    }
}
