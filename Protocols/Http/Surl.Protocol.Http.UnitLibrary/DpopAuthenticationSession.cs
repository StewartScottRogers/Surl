using System.Text;
using Surl.Dpop;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// Takes a token only as <c>Authorization: DPoP &lt;token&gt;</c> with one valid proof (RFC 9449 sections 7 and 9; ADR-0223
/// decision 4). A Bearer token, an unknown or wrongly bound token is <c>invalid_token</c>, a refused proof
/// <c>invalid_dpop_proof</c>, and a proof without the current nonce <c>use_dpop_nonce</c> with a fresh <c>DPoP-Nonce</c>. A
/// valid proof's token is then judged by the inner session as a Bearer token. Every other scheme goes to the inner session,
/// whose <c>Bearer</c> challenge is replaced by the <c>DPoP</c> one.
/// </summary>
/// <param name="inner">The session that knows the tokens.</param>
/// <param name="requirement">The checker, nonces and bound thumbprints.</param>
/// <param name="context">The exchange; its scheme is the one the connection really used.</param>
/// <param name="provider">The OAuth 2.0 provider whose tokens may be bound to a key (ADR-0223 decision 5), or <see langword="null"/> when there is none.</param>
internal sealed class DpopAuthenticationSession(IHttpAuthenticationSession inner, DpopRequirement requirement, ExchangeContext context, OpenIdProviderHost? provider = null) : IHttpAuthenticationSession
{
    private const string InvalidToken = "invalid_token";
    private const string InvalidProof = "invalid_dpop_proof";

    /// <inheritdoc/>
    public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
    {
        var authorization = FieldValue(request, "Authorization");
        var separator = authorization?.IndexOf(' ') ?? -1;
        var scheme = authorization is null ? null : separator < 0 ? authorization : authorization[..separator];

        if (string.Equals(scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            Publish(DpopEvent.TokenRefused, request, string.Empty, "bearer-not-allowed");

            return Refusal(InvalidToken, null);
        }

        if (!string.Equals(scheme, "DPoP", StringComparison.OrdinalIgnoreCase))
        {
            return Challenged(await inner.JudgeAsync(request, cancellationToken), null);
        }

        return await JudgeDpopAsync(request, separator < 0 ? string.Empty : authorization![(separator + 1)..].Trim(), cancellationToken);
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> CreateChallenges() => Challenges(inner.CreateChallenges(), null);

    private async ValueTask<HttpAuthenticationVerdict> JudgeDpopAsync(HttpAuthenticationRequest request, string token, CancellationToken cancellationToken)
    {
        var nonce = requirement.Nonces?.Current(DpopNonceLabel.ResourceServer);
        var proofs = request.Fields.Where(field => IsField(field, "DPoP")).Select(field => field.Value).ToList();
        var result = requirement.Checker.Check(new DpopProofRequest(proofs, request.Method, context.Scheme, FieldValue(request, "Host") ?? string.Empty, request.Target, token, nonce));

        if (!result.IsValid)
        {
            return RefuseProof(request, result.Reason, nonce);
        }

        PublishAcceptedProof(request, result.Thumbprint!);

        var bearer = request with { Fields = request.Fields.Select(field => IsField(field, "Authorization") ? new("Authorization", "Bearer " + token) : field).ToList() };
        var verdict = await inner.JudgeAsync(bearer, cancellationToken);

        if (verdict.Outcome != HttpAuthenticationOutcome.Proceed)
        {
            var reason = provider?.IsExpired(Encoding.Latin1.GetBytes(token)) == true ? "token-expired" : "token-unknown";
            Publish(DpopEvent.TokenRefused, request, result.Thumbprint!, reason);

            return Challenged(verdict, InvalidToken);
        }

        if (IsHeldByItsKey(token, result.Thumbprint!))
        {
            return verdict;
        }

        Publish(DpopEvent.TokenRefused, request, result.Thumbprint!, "token-key-mismatch");

        return Refusal(InvalidToken, null);
    }

    // A provider token bound at the token endpoint (RFC 9449 section 6.1) is taken only with a proof by its key, and --dpop-bind does not
    // touch it; any other token is judged by the configured thumbprints, of which none means any key.
    private bool IsHeldByItsKey(string token, string thumbprint)
    {
        var boundKey = provider?.KeyThumbprintOf(Encoding.Latin1.GetBytes(token));

        return boundKey is not null
            ? string.Equals(boundKey, thumbprint, StringComparison.Ordinal)
            : requirement.BoundThumbprints.Count == 0 || requirement.BoundThumbprints.Contains(thumbprint);
    }

    private HttpAuthenticationVerdict RefuseProof(HttpAuthenticationRequest request, DpopProofReason reason, string? nonce)
    {
        Publish(DpopEvent.ProofRefused, request, string.Empty, reason.NameOf());

        if (reason != DpopProofReason.NonceRequired)
        {
            return Refusal(InvalidProof, null);
        }

        Publish(DpopEvent.NonceIssued, request, string.Empty, string.Empty);

        return Refusal("use_dpop_nonce", [new("DPoP-Nonce", nonce!), new("Cache-Control", "no-store")]);
    }

    // A remembered proof is a change to the dpop store: one event, named for how many proofs are now remembered (ADR-0223 decision 7).
    private void PublishAcceptedProof(HttpAuthenticationRequest request, string thumbprint)
    {
        Publish(DpopEvent.ProofAccepted, request, thumbprint, string.Empty);
        context.Events.Publish(new StoreChangedEvent(DpopRequirement.StoreName, StoreChange.Written, $"proofs/{requirement.ReplaySet.Count}", null, context.ExchangeId));
    }

    private void Publish(string action, HttpAuthenticationRequest request, string thumbprint, string reason)
    {
        var query = request.Target.IndexOf('?', StringComparison.Ordinal);

        context.Events.Publish(new DpopEvent(context.ExchangeId, action, query < 0 ? request.Target : request.Target[..query], thumbprint, reason));
    }

    private HttpAuthenticationVerdict Refusal(string error, IReadOnlyList<KeyValuePair<string, string>>? fields) =>
        new(HttpAuthenticationOutcome.Challenge, Challenges(inner.CreateChallenges(), error), null, ResponseFields: fields);

    // A challenge the inner session gave stays as it was, unless it is Bearer's, which this session's DPoP challenge replaces.
    private HttpAuthenticationVerdict Challenged(HttpAuthenticationVerdict verdict, string? error) =>
        verdict.Outcome == HttpAuthenticationOutcome.Challenge
            ? verdict with { WwwAuthenticateValues = Challenges(verdict.WwwAuthenticateValues, error) }
            : verdict;

    private List<string> Challenges(IReadOnlyList<string> innerChallenges, string? error) =>
        [requirement.Challenge(error), .. innerChallenges.Where(challenge => !IsBearer(challenge))];

    private static bool IsBearer(string challenge) =>
        challenge.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase) && (challenge.Length == 6 || challenge[6] is ' ' or ',');

    private static bool IsField(KeyValuePair<string, string> field, string name) => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase);

    private static string? FieldValue(HttpAuthenticationRequest request, string name)
    {
        foreach (var field in request.Fields)
        {
            if (IsField(field, name))
            {
                return field.Value;
            }
        }

        return null;
    }
}
