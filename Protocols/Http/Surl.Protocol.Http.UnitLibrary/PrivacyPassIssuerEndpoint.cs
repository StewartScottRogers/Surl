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
    {
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(requestPath);
        if (!IsPlainAbsolutePath(requestPath) || requestPath == IssuerDirectory.WellKnownPath)
        {
            throw new ArgumentException("The issuer request path must be an absolute path with no query, fragment or '..' segment, and not the directory's.", nameof(requestPath));
        }

        Issuer = issuer;
        RequestPath = requestPath;
        DirectoryBytes = IssuerDirectory.Write(requestPath, [issuer.TokenKey]);
    }

    /// <summary>The issuer that signs.</summary>
    public TokenIssuer Issuer { get; }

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
