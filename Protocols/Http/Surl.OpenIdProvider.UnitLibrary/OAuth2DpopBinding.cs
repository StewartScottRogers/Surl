using Surl.Dpop;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.OpenIdProvider;

/// <summary>
/// What turns on DPoP at the token endpoint (RFC 9449 section 5; ADR-0223 decision 5): the instance's proof checker and, when
/// nonces are on, the nonce source whose <see cref="DpopNonceLabel.AuthorizationServer"/> stream this endpoint draws from, which
/// is not the resource server's. The endpoint honours a <c>DPoP</c> header only when it is given one.
/// </summary>
/// <param name="checker">Judges a proof; its replay set and clock are the instance's.</param>
/// <param name="nonces">The nonce source, or <see langword="null"/> when nonces are off.</param>
/// <param name="events">Where a <see cref="DpopEvent.TokenBound"/> event is published when a bound token is issued, or <see langword="null"/> to publish none.</param>
public sealed class OAuth2DpopBinding(DpopProofChecker checker, DpopNonceSource? nonces = null, ISurlEventPublisher? events = null)
{
    private const string ProofFieldName = "DPoP";

    /// <summary>The signature algorithms a proof may use, which discovery publishes (RFC 9449 section 5.1).</summary>
    internal IReadOnlyList<string> AlgorithmNames => checker.AlgorithmNames;

    /// <summary>
    /// Publishes that a token was issued bound to a proof's key: the request's path without its query, the key's thumbprint, no
    /// token, proof, nonce or <c>jti</c>.
    /// </summary>
    /// <param name="request">The token request.</param>
    /// <param name="thumbprint">The RFC 7638 thumbprint of the proof's key.</param>
    /// <param name="exchangeId">The exchange the token request arrived on, or <see langword="null"/> when the caller has none.</param>
    internal void PublishTokenBound(HttpRequest request, string thumbprint, long? exchangeId)
    {
        var query = request.Target.IndexOf('?', StringComparison.Ordinal);
        var path = query < 0 ? request.Target : request.Target[..query];

        events?.Publish(new DpopEvent(exchangeId, DpopEvent.TokenBound, path, thumbprint, string.Empty));
    }

    /// <summary>
    /// Judges the <c>DPoP</c> header of a token request: the request's method, its target as <c>htu</c>, and no access token, so no <c>ath</c>.
    /// </summary>
    /// <param name="request">The token request.</param>
    /// <param name="scheme">The scheme the connection really used, never the one a peer names.</param>
    /// <returns>No key for a request with no <c>DPoP</c> header; the proof's key when valid; otherwise the error to answer.</returns>
    internal OAuth2DpopOutcome Judge(HttpRequest request, string scheme)
    {
        var proofs = request.Fields.Where(field => string.Equals(field.Key, ProofFieldName, StringComparison.OrdinalIgnoreCase)).Select(field => field.Value).ToList();
        if (proofs.Count == 0)
        {
            return OAuth2DpopOutcome.NoProof;
        }

        var nonce = nonces?.Current(DpopNonceLabel.AuthorizationServer);
        var host = request.Fields.FirstOrDefault(field => string.Equals(field.Key, "Host", StringComparison.OrdinalIgnoreCase)).Value;
        var result = checker.Check(new DpopProofRequest(proofs, request.Method, scheme, request.Authority ?? host ?? string.Empty, request.Target, null, nonce));

        if (result.IsValid)
        {
            return new OAuth2DpopOutcome(result.Thumbprint, null, null);
        }

        return result.Reason == DpopProofReason.NonceRequired
            ? new OAuth2DpopOutcome(null, OAuth2Error.UseDpopNonce, nonce)
            : new OAuth2DpopOutcome(null, OAuth2Error.InvalidDpopProof, null);
    }
}
