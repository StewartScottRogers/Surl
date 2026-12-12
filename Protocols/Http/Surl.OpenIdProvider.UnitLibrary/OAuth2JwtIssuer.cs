using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// Issues the provider's signed tokens (ADR-0211, decision 7): JWT access tokens of RFC 9068 and ID tokens of OpenID
/// Connect Core 1.0 section 2, both ES256 with the key the JWK Set publishes, so a test verifies a token from the JWKS alone.
/// Times come from the injected <see cref="TimeProvider"/> and each <c>jti</c> from the injected <see cref="IProviderRandom"/>.
/// ES256 signatures differ from run to run, so a test compares claims, not whole tokens.
/// </summary>
/// <param name="timeProvider">The clock <c>iat</c>, <c>exp</c> and liveness come from.</param>
/// <param name="random">Where the signing key's scalar (when none is supplied) and every <c>jti</c> are drawn from.</param>
/// <param name="signingKey">The key to sign with, or <see langword="null"/> for one made from <paramref name="random"/>.</param>
public sealed class OAuth2JwtIssuer(TimeProvider timeProvider, IProviderRandom random, OAuth2SigningKey? signingKey = null)
{
    private const int TokenIdByteCount = 16;
    private const string AccessTokenType = "at+jwt";
    private const string IdTokenType = "JWT";
    private static readonly HashSet<string> FixedIdTokenClaims =
        new(["iss", "sub", "aud", "exp", "iat", "auth_time", "nonce", "at_hash"], StringComparer.Ordinal);

    internal OAuth2SigningKey SigningKey { get; } = signingKey ?? new(random);

    /// <summary>
    /// The public key that verifies every token this issuer signs: what the JWK Set publishes.
    /// </summary>
    public JsonWebKey PublicKey => SigningKey.PublicKey;

    /// <summary>
    /// Issues a JWT access token (RFC 9068 section 2.2): <c>typ</c> <c>at+jwt</c>; <c>iss</c>, <c>exp</c>, <c>aud</c>, <c>sub</c>,
    /// <c>client_id</c>, <c>iat</c>, <c>jti</c>, and <c>scope</c> when one was granted. The audience is the issuer, because the
    /// provider and the HTTP server that honours the token are one resource server.
    /// </summary>
    /// <param name="issuer">The issuer identifier.</param>
    /// <param name="clientId">The client the token was issued to.</param>
    /// <param name="subject">Who the token stands for.</param>
    /// <param name="scope">The scope granted, or <see langword="null"/>.</param>
    /// <param name="lifetimeSeconds">The lifetime in whole seconds.</param>
    /// <param name="keyThumbprint">The thumbprint of the DPoP key the token is bound to; it is written as <c>"cnf":{"jkt":"..."}</c> (RFC 9449 section 6.1). Nothing is written when <see langword="null"/>.</param>
    /// <returns>The compact JWS.</returns>
    public string IssueAccessToken(string issuer, string clientId, string subject, string? scope, int lifetimeSeconds, string? keyThumbprint = null)
    {
        var issuedAt = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var payload = WritePayload(writer =>
        {
            writer.WriteString("iss", issuer);
            writer.WriteNumber("exp", issuedAt + lifetimeSeconds);
            writer.WriteString("aud", issuer);
            writer.WriteString("sub", subject);
            writer.WriteString("client_id", clientId);
            writer.WriteNumber("iat", issuedAt);
            writer.WriteString("jti", Base64Url.Encode(random.NextBytes(ProviderRandomKind.TokenId, TokenIdByteCount)));
            if (scope is not null)
            {
                writer.WriteString("scope", scope);
            }

            if (keyThumbprint is not null)
            {
                writer.WriteStartObject("cnf");
                writer.WriteString("jkt", keyThumbprint);
                writer.WriteEndObject();
            }
        });

        return SigningKey.Sign(payload, AccessTokenType);
    }

    /// <summary>
    /// Issues an ID token (OpenID Connect Core 1.0 section 2): <c>typ</c> <c>JWT</c>; <c>iss</c>, <c>sub</c>, <c>aud</c> (the client
    /// id), <c>exp</c>, <c>iat</c>, <c>auth_time</c>, <c>nonce</c> when the request had one, <c>at_hash</c> (section 3.1.3.6) when an
    /// access token goes with it, and the user's claims.
    /// </summary>
    /// <param name="request">What the token says.</param>
    /// <returns>The compact JWS.</returns>
    public string IssueIdToken(OAuth2IdTokenRequest request)
    {
        var issuedAt = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var payload = WritePayload(writer =>
        {
            writer.WriteString("iss", request.Issuer);
            writer.WriteString("sub", request.Subject);
            writer.WriteString("aud", request.ClientId);
            writer.WriteNumber("exp", issuedAt + request.LifetimeSeconds);
            writer.WriteNumber("iat", issuedAt);
            writer.WriteNumber("auth_time", request.AuthTime.ToUnixTimeSeconds());
            if (request.Nonce is not null)
            {
                writer.WriteString("nonce", request.Nonce);
            }

            if (request.AccessToken is not null)
            {
                writer.WriteString("at_hash", AccessTokenHash(request.AccessToken));
            }

            WriteUserClaims(writer, request.UserClaims);
        });

        return SigningKey.Sign(payload, IdTokenType);
    }

    /// <summary>
    /// Says whether a token is a JWT access token this issuer signed whose <c>exp</c> has not passed on the injected clock.
    /// </summary>
    /// <param name="token">The token as a client sent it.</param>
    /// <returns>
    /// <see langword="false"/> for a token another key signed, one that is not <c>at+jwt</c> (an ID token, say), one that is
    /// malformed, and one whose <c>exp</c> is at or before now.
    /// </returns>
    public bool IsLiveAccessToken(string token)
    {
        var verification = Jws.Verify(token, SigningKey.PublicKey);
        if (!verification.IsValid || !string.Equals(verification.Header!.Type, AccessTokenType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var claims = JsonDocument.Parse(verification.Payload);

        return claims.RootElement.GetProperty("exp").GetInt64() > timeProvider.GetUtcNow().ToUnixTimeSeconds();
    }

    private static string AccessTokenHash(string accessToken)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(accessToken));

        return Base64Url.Encode(hash.AsSpan(0, hash.Length / 2));
    }

    private static void WriteUserClaims(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> userClaims)
    {
        foreach (var (name, value) in userClaims.OrderBy(claim => claim.Key, StringComparer.Ordinal))
        {
            if (FixedIdTokenClaims.Contains(name))
            {
                continue;
            }

            if (name == "email_verified" && bool.TryParse(value, out var verified))
            {
                writer.WriteBoolean(name, verified);
            }
            else
            {
                writer.WriteString(name, value);
            }
        }
    }

    private static byte[] WritePayload(Action<Utf8JsonWriter> writeClaims)
    {
        var json = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writeClaims(writer);
            writer.WriteEndObject();
        }

        return json.WrittenMemory.ToArray();
    }
}
