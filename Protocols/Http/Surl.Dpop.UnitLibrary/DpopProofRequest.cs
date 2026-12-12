namespace Surl.Dpop;

/// <summary>The request a DPoP proof is checked against.</summary>
/// <param name="ProofFields">The values of every <c>DPoP</c> request field, in order; the checker is told how many there were.</param>
/// <param name="Method">The request method, compared case-sensitively with <c>htm</c>.</param>
/// <param name="Scheme">The scheme the connection really used (<c>http</c> or <c>https</c>).</param>
/// <param name="Authority">The authority the client addressed: the <c>Host</c> field, or <c>:authority</c> over HTTP/2 and HTTP/3.</param>
/// <param name="Target">The request target (path, and a query that is ignored), such as <c>/a/b?c=d</c>.</param>
/// <param name="AccessToken">The access token presented with the proof, whose SHA-256 the <c>ath</c> claim must equal; <see langword="null" /> for a request that carries none (a token request).</param>
/// <param name="RequiredNonce">The current server nonce the <c>nonce</c> claim must equal; <see langword="null" /> when nonces are off.</param>
public sealed record DpopProofRequest(
    IReadOnlyList<string> ProofFields,
    string Method,
    string Scheme,
    string Authority,
    string Target,
    string? AccessToken,
    string? RequiredNonce);
