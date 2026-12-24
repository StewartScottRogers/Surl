using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.Dpop;

/// <summary>
/// Checks a DPoP proof as RFC 9449 section 4.3 says, in ADR-0223 decision 3's order, so a test sees a deterministic reason:
/// the field and JWS, the header, the signature, the claims, <c>htm</c>, <c>htu</c>, <c>nonce</c>, <c>iat</c>, <c>ath</c> and
/// last the <c>jti</c> replay set. A proof is remembered only when every other check passed. It never throws on a peer's bytes.
/// </summary>
public sealed class DpopProofChecker
{
    private readonly TimeProvider _time;
    private readonly DpopProofPolicy _policy;
    private readonly DpopReplaySet _replaySet;

    /// <summary>Makes a checker.</summary>
    /// <param name="time">The clock <c>iat</c> is judged against.</param>
    /// <param name="policy">The allowed algorithms and the <c>iat</c> window.</param>
    /// <param name="replaySet">This instance's remembered <c>jti</c> values.</param>
    public DpopProofChecker(TimeProvider time, DpopProofPolicy policy, DpopReplaySet replaySet)
    {
        _time = time;
        _policy = policy;
        _replaySet = replaySet;
    }

    /// <summary>The names of the signature algorithms a proof may use, sorted ordinally.</summary>
    public IReadOnlyList<string> AlgorithmNames => _policy.AlgorithmNames;

    /// <summary>Checks a request's proof.</summary>
    /// <param name="request">The proof fields and the request they arrived on.</param>
    /// <returns>Valid with the key's RFC 7638 thumbprint, or the one reason the proof was refused.</returns>
    public DpopProofResult Check(DpopProofRequest request)
    {
        var reading = DpopProofReader.Read(request.ProofFields, _policy);

        if (reading.Reason != DpopProofReason.Valid)
        {
            return Refuse(reading.Reason);
        }

        var (claimReason, claims) = DpopClaims.Read(reading.Payload);

        if (claimReason != DpopProofReason.Valid)
        {
            return Refuse(claimReason);
        }

        var now = _time.GetUtcNow();
        var thumbprint = reading.Key!.Thumbprint();
        var failure = CheckRequestClaims(request, claims!)
            ?? CheckNonce(request, claims!)
            ?? CheckIssuedAt(claims!, now)
            ?? CheckAccessTokenHash(request, claims!)
            ?? Remember(claims!, now, thumbprint);

        return failure is null
            ? new DpopProofResult(DpopProofReason.Valid, thumbprint)
            : Refuse(failure.Value);
    }

    private static DpopProofResult Refuse(DpopProofReason reason)
    {
        return new DpopProofResult(reason, null);
    }

    private static DpopProofReason? CheckRequestClaims(DpopProofRequest request, DpopClaims claims)
    {
        if (claims.Method != request.Method)
        {
            return DpopProofReason.MethodMismatch;
        }

        return DpopTargetUri.Matches(claims.Uri, request.Scheme, request.Authority, request.Target)
            ? null
            : DpopProofReason.UriMismatch;
    }

    private static DpopProofReason? CheckNonce(DpopProofRequest request, DpopClaims claims)
    {
        return request.RequiredNonce is not null && claims.Nonce != request.RequiredNonce
            ? DpopProofReason.NonceRequired
            : null;
    }

    private DpopProofReason? CheckIssuedAt(DpopClaims claims, DateTimeOffset now)
    {
        var current = now.ToUnixTimeSeconds();
        var window = (long)_policy.IatWindow.TotalSeconds;

        if (claims.IssuedAt < current - window)
        {
            return DpopProofReason.IatTooOld;
        }

        return claims.IssuedAt > current + window ? DpopProofReason.IatInTheFuture : null;
    }

    private static DpopProofReason? CheckAccessTokenHash(DpopProofRequest request, DpopClaims claims)
    {
        if (request.AccessToken is null)
        {
            return null;
        }

        if (claims.AccessTokenHash is null)
        {
            return DpopProofReason.AthMissing;
        }

        var expected = Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(request.AccessToken)));

        return claims.AccessTokenHash == expected ? null : DpopProofReason.AthMismatch;
    }

    private DpopProofReason? Remember(DpopClaims claims, DateTimeOffset now, string thumbprint)
    {
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(claims.IssuedAt) + _policy.IatWindow;

        return _replaySet.TryRemember(claims.Jti, expiresAt, now, thumbprint) switch
        {
            DpopReplayOutcome.AlreadySeen => DpopProofReason.JtiReplayed,
            DpopReplayOutcome.Full => DpopProofReason.ReplaySetFull,
            _ => null,
        };
    }
}
