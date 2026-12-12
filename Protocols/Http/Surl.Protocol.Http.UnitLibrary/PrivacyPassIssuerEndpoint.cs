using Surl.PrivacyPass;

namespace Surl.Protocol.Http;

/// <summary>
/// The Privacy Pass issuer the HTTP server hosts (ADR-0224 decision 3): one token key, the path a <c>TokenRequest</c> is posted to
/// and the issuer directory that advertises both (RFC 9578 section 4). It holds the private key only through its
/// <see cref="TokenIssuer"/> and never writes it anywhere.
/// </summary>
public sealed class PrivacyPassIssuerEndpoint
{
    /// <summary>The path a <c>TokenRequest</c> is posted to when none is chosen.</summary>
    public const string DefaultRequestPath = "/privacy-pass/token-request";

    /// <summary>The largest request body read, in bytes; a type 2 <c>TokenRequest</c> is 259.</summary>
    public const int MaxBodyBytes = 1024;

    /// <summary>The media type of an issuance request (RFC 9578 section 8.3.2).</summary>
    public const string RequestMediaType = "application/private-token-request";

    /// <summary>The media type of an issuance response (RFC 9578 section 8.3.3).</summary>
    public const string ResponseMediaType = "application/private-token-response";

    /// <summary>Makes an endpoint.</summary>
    /// <param name="issuer">The issuer that signs blinded messages.</param>
    /// <param name="requestPath">The absolute path, without a query or fragment and without a <c>..</c> segment, that is advertised as <c>issuer-request-uri</c>.</param>
    /// <exception cref="ArgumentNullException">The issuer or the path is null.</exception>
    /// <exception cref="ArgumentException">The path is not an absolute path, or is the directory's own.</exception>
    public PrivacyPassIssuerEndpoint(TokenIssuer issuer, string requestPath = DefaultRequestPath)
        : this(issuer ?? throw new ArgumentNullException(nameof(issuer)), null, requestPath)
    {
    }

    /// <summary>Makes an endpoint that serves token type 2, token type 1 or both (ADR-0224 decision 1, BL-2812).</summary>
    /// <param name="issuer">The type 2 (blind RSA) issuer, or <see langword="null"/> when the endpoint serves type 1 only.</param>
    /// <param name="voprfIssuer">The type 1 (VOPRF) issuer, or <see langword="null"/> when the endpoint serves type 2 only.</param>
    /// <param name="requestPath">The absolute path, without a query or fragment and without a <c>..</c> segment, that is advertised as <c>issuer-request-uri</c>.</param>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    /// <exception cref="ArgumentException">Both issuers are null, or the path is not an absolute path, or is the directory's own.</exception>
    public PrivacyPassIssuerEndpoint(TokenIssuer? issuer, VoprfTokenIssuer? voprfIssuer, string requestPath = DefaultRequestPath)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        if (issuer is null && voprfIssuer is null)
        {
            throw new ArgumentException("An issuer endpoint serves at least one token type.", nameof(issuer));
        }

        if (!IsPlainAbsolutePath(requestPath) || requestPath == IssuerDirectory.WellKnownPath)
        {
            throw new ArgumentException("The issuer request path must be an absolute path with no query, fragment or '..' segment, and not the directory's.", nameof(requestPath));
        }

        Issuer = issuer;
        VoprfIssuer = voprfIssuer;
        RequestPath = requestPath;
        DirectoryBytes = IssuerDirectory.Write(
            requestPath,
            issuer is null ? [] : [issuer.TokenKey],
            voprfIssuer is null ? [] : [voprfIssuer.TokenKey]);
        PrimaryKeyId = issuer is null ? voprfIssuer!.TokenKey.KeyId.ToArray() : issuer.TokenKey.KeyId.ToArray();
    }

    /// <summary>The type 2 issuer that signs, or <see langword="null"/> when the endpoint serves type 1 only.</summary>
    public TokenIssuer? Issuer { get; }

    /// <summary>The type 1 issuer that evaluates, or <see langword="null"/> when the endpoint serves type 2 only.</summary>
    public VoprfTokenIssuer? VoprfIssuer { get; }

    /// <summary>The key ID events name when no token type is known: the type 2 key's, else the type 1 key's.</summary>
    internal byte[] PrimaryKeyId { get; }

    /// <summary>The path a <c>TokenRequest</c> is posted to.</summary>
    public string RequestPath { get; }

    internal byte[] DirectoryBytes { get; }

    internal static bool ClaimsDirectory(string path) => path == IssuerDirectory.WellKnownPath;

    internal bool ClaimsRequestPath(string path) => path == RequestPath;

    private static bool IsPlainAbsolutePath(string path) =>
        path.StartsWith('/')
        && path.IndexOfAny(['?', '#', ' ', '\\']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);
}
