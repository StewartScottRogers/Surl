using Surl.Dpop;
using Surl.Protocol.Abstractions;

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
internal sealed class DpopAuthenticationSession(IHttpAuthenticationSession inner, DpopRequirement requirement, ExchangeContext context) : IHttpAuthenticationSession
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
            return result.Reason == DpopProofReason.NonceRequired
                ? Refusal("use_dpop_nonce", [new("DPoP-Nonce", nonce!), new("Cache-Control", "no-store")])
                : Refusal(InvalidProof, null);
        }

        var bearer = request with { Fields = request.Fields.Select(field => IsField(field, "Authorization") ? new("Authorization", "Bearer " + token) : field).ToList() };
        var verdict = await inner.JudgeAsync(bearer, cancellationToken);

        if (verdict.Outcome != HttpAuthenticationOutcome.Proceed)
        {
            return Challenged(verdict, InvalidToken);
        }

        return requirement.BoundThumbprints.Count == 0 || requirement.BoundThumbprints.Contains(result.Thumbprint!)
            ? verdict
            : Refusal(InvalidToken, null);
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
