using System.Buffers;
using System.Text.Json;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// The two documents the provider publishes (ADR-0211, decision 7): the discovery document of OpenID Connect Discovery 1.0
/// section 3 and RFC 8414 section 2, and the JWK Set of RFC 7517 section 5 holding the public signing key alone. Both are
/// <c>application/json</c> and <c>Cache-Control: no-store</c>, so a test that changes a key never meets a stale copy.
/// </summary>
/// <param name="tokenPath">The token endpoint's path, which the document names as <c>token_endpoint</c>.</param>
/// <param name="key">The signing key, whose public half the JWK Set publishes.</param>
/// <param name="grantTypes">The grant types the token endpoint accepts, which the document names as <c>grant_types_supported</c>.</param>
/// <param name="dpopAlgorithms">The algorithms a DPoP proof may use at the token endpoint; <see langword="null"/> when it ignores proofs.</param>
/// <param name="authorization">The authorization endpoint, which the document then names; <see langword="null"/> when the code grant is not served.</param>
/// <param name="servesDeviceGrant">Whether the device grant is served, so the document names the device authorization endpoint.</param>
internal sealed class OpenIdDocumentEndpoint(
    string tokenPath,
    OAuth2SigningKey key,
    string[] grantTypes,
    IReadOnlyList<string>? dpopAlgorithms,
    OAuth2AuthorizationEndpoint? authorization = null,
    bool servesDeviceGrant = false)
{
    /// <summary>The path of the OpenID Connect discovery document (OpenID Connect Discovery 1.0 section 4).</summary>
    public const string OpenIdConfigurationPath = "/.well-known/openid-configuration";

    /// <summary>The path of the authorization server metadata (RFC 8414 section 3).</summary>
    public const string AuthorizationServerMetadataPath = "/.well-known/oauth-authorization-server";

    /// <summary>The path of the JWK Set, named by <c>jwks_uri</c>.</summary>
    public const string JwksPath = "/oauth2/jwks";

    /// <summary>
    /// Says whether a path is one of the documents'.
    /// </summary>
    /// <param name="path">The request path, without its query.</param>
    /// <returns><see langword="true"/> for the three document paths.</returns>
    public static bool Claims(string path) =>
        path is OpenIdConfigurationPath or AuthorizationServerMetadataPath or JwksPath;

    /// <summary>
    /// Answers a request made to a document path.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="path">The request path, without its query; one that <see cref="Claims"/> accepts.</param>
    /// <param name="issuer">The issuer, or <see langword="null"/> when none is known.</param>
    /// <returns>The document for <c>GET</c>; <c>405</c> for another method; <c>503</c> when no issuer is known.</returns>
    public HttpAnswer Answer(HttpRequest request, string path, string? issuer)
    {
        if (request.Method != "GET")
        {
            return Plain(request, HttpStatus.MethodNotAllowed, [new("Allow", "GET")]);
        }

        if (issuer is null)
        {
            return Plain(request, HttpStatus.ServiceUnavailable, []);
        }

        return path == JwksPath
            ? Json(request, $$"""{"keys":[{{key.PublicKey.ToJson()}}]}""")
            : Json(request, DiscoveryDocument(issuer));
    }

    private string DiscoveryDocument(string issuer)
    {
        var json = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writer.WriteString("issuer", issuer);
            if (authorization is not null)
            {
                writer.WriteString("authorization_endpoint", issuer + OAuth2AuthorizationEndpoint.AuthorizePath);
            }

            writer.WriteString("token_endpoint", issuer + tokenPath);
            writer.WriteString("jwks_uri", issuer + JwksPath);
            WriteStrings(writer, "response_types_supported", authorization is null ? [] : ["code"]);
            if (servesDeviceGrant)
            {
                writer.WriteString("device_authorization_endpoint", issuer + OAuth2DeviceAuthorizationEndpoint.DevicePath);
            }

            WriteStrings(writer, "grant_types_supported", grantTypes);
            if (authorization is not null || servesDeviceGrant)
            {
                // The scopes that change an answer: openid asks for an ID token, the others for its claims.
                WriteStrings(writer, "scopes_supported", ["openid", "profile", "email"]);
            }

            WriteStrings(writer, "subject_types_supported", ["public"]);
            WriteStrings(writer, "id_token_signing_alg_values_supported", [key.PublicKey.Algorithm!]);
            WriteStrings(
                writer,
                "token_endpoint_auth_methods_supported",
                authorization is null && !servesDeviceGrant ? ["client_secret_basic", "client_secret_post"] : ["client_secret_basic", "client_secret_post", "none"]);
            WriteAuthorizationRequestSupport(writer);
            if (dpopAlgorithms is not null)
            {
                WriteStrings(writer, "dpop_signing_alg_values_supported", dpopAlgorithms);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(json.WrittenSpan);
    }

    // What an authorization request may use, written only when there is an authorization endpoint. Response modes and
    // request_uri default to more than it takes (RFC 8414 section 2, OpenID Connect Discovery section 3).
    private void WriteAuthorizationRequestSupport(Utf8JsonWriter writer)
    {
        if (authorization is null)
        {
            return;
        }

        WriteStrings(writer, "response_modes_supported", ["query"]);
        writer.WriteBoolean("request_uri_parameter_supported", false);
        WriteStrings(writer, "code_challenge_methods_supported", authorization.AllowsPlainChallenge ? ["S256", "plain"] : ["S256"]);
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static HttpAnswer Json(HttpRequest request, string json)
    {
        var body = System.Text.Encoding.UTF8.GetBytes(json);

        return Answer(
            request,
            HttpStatus.Ok,
            [
                new("Content-Type", "application/json"),
                new("Cache-Control", "no-store"),
                new("Content-Length", body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ],
            new HttpAnswerBody.Bytes(body));
    }

    private static HttpAnswer Plain(HttpRequest request, HttpStatus status, List<KeyValuePair<string, string>> fields) =>
        Answer(request, status, [.. fields, new("Cache-Control", "no-store"), new("Content-Length", "0")], HttpAnswerBody.None);

    private static HttpAnswer Answer(HttpRequest request, HttpStatus status, List<KeyValuePair<string, string>> fields, HttpAnswerBody body) =>
        new(status, fields, body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
}
