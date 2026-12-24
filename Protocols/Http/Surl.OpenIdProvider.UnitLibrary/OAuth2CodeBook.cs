using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The authorization codes the provider has issued (ADR-0211, decision 5). A code lives 60 seconds on the injected
/// <see cref="TimeProvider"/>, is single use, and is kept only as a SHA-256, so neither a listing nor a snapshot holds a usable code.
/// </summary>
/// <param name="timeProvider">The clock a code's lifetime is counted on.</param>
/// <param name="random">Where code values are drawn from.</param>
public sealed class OAuth2CodeBook(TimeProvider timeProvider, IProviderRandom random)
{
    /// <summary>
    /// How long a code lives, in seconds (ADR-0211, decision 4: fixed).
    /// </summary>
    public const int CodeLifetimeSeconds = 60;

    private const int CodeValueByteCount = 32;

    /// <summary>
    /// Tells whoever watches that a code was issued or used. The change names the client and the code id, never the value.
    /// </summary>
    public event Action<OAuth2BookChange>? Changed;

    private readonly Dictionary<string, CodeEntry> entriesByValueHash = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private long issuedCount;

    /// <summary>
    /// Issues a code bound to what the authorize request named.
    /// </summary>
    /// <param name="issue">What the code is bound to.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The code, with its value.</returns>
    public OAuth2IssuedCode Issue(OAuth2CodeIssue issue, long? exchangeId = null)
    {
        var value = Convert.ToBase64String(random.NextBytes(ProviderRandomKind.AuthorizationCode, CodeValueByteCount))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string id;
        lock (gate)
        {
            id = "code-" + (++issuedCount).ToString(System.Globalization.CultureInfo.InvariantCulture);
            entriesByValueHash[HashValue(value)] = new CodeEntry(id, WithoutPlainVerifier(issue), timeProvider.GetUtcNow().AddSeconds(CodeLifetimeSeconds));
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, CodeName(issue.ClientId, id), exchangeId));

        return new OAuth2IssuedCode(id, value);
    }

    /// <summary>
    /// Presents a code. A live code of this client becomes used whatever the rest of the exchange finds, so a wrong verifier
    /// burns it; a used code reports the tokens it made.
    /// </summary>
    /// <param name="value">The code presented.</param>
    /// <param name="clientId">The client presenting it.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>What was found.</returns>
    public OAuth2CodeRedemption Redeem(string value, string clientId, long? exchangeId = null)
    {
        var redemption = RedeemHeld(value, clientId);
        if (redemption.Outcome == OAuth2CodeRedemptionOutcome.Redeemed)
        {
            Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, CodeName(clientId, redemption.CodeId!), exchangeId));
        }

        return redemption;
    }

    private OAuth2CodeRedemption RedeemHeld(string value, string clientId)
    {
        lock (gate)
        {
            if (!entriesByValueHash.TryGetValue(HashValue(value), out var entry) || entry.Issue.ClientId != clientId)
            {
                return NotRedeemable();
            }

            if (entry.IsUsed)
            {
                return new OAuth2CodeRedemption(OAuth2CodeRedemptionOutcome.Reused, null, entry.Id, [.. entry.TokenIds]);
            }

            if (timeProvider.GetUtcNow() >= entry.ExpiresAt)
            {
                return NotRedeemable();
            }

            entry.IsUsed = true;

            return new OAuth2CodeRedemption(OAuth2CodeRedemptionOutcome.Redeemed, entry.Issue, entry.Id, []);
        }
    }

    /// <summary>
    /// Records that a code made a token, so a reuse of the code can revoke it.
    /// </summary>
    /// <param name="codeId">The code's id.</param>
    /// <param name="tokenId">The token's id in the token book.</param>
    public void AttachToken(string codeId, string tokenId)
    {
        lock (gate)
        {
            entriesByValueHash.Values.First(entry => entry.Id == codeId).TokenIds.Add(tokenId);
        }
    }

    /// <summary>
    /// Lists every code the book holds, without a value, in the order issued.
    /// </summary>
    /// <returns>One summary per code.</returns>
    public IReadOnlyList<OAuth2CodeSummary> List()
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();

            return [.. entriesByValueHash.Values
                .OrderBy(entry => IdNumber(entry.Id))
                .Select(entry => new OAuth2CodeSummary(
                    entry.Id,
                    entry.Issue.ClientId,
                    entry.Issue.Subject,
                    entry.Issue.Scope,
                    StateOf(entry, now)))];
        }
    }

    /// <summary>
    /// Drops every code and starts numbering ids again.
    /// </summary>
    public void Reset()
    {
        lock (gate)
        {
            entriesByValueHash.Clear();
            issuedCount = 0;
        }
    }

    /// <summary>
    /// Takes the book as it stands, each code with what remains of its lifetime. A code is held as its SHA-256, so the snapshot
    /// holds no usable code and, for a <c>plain</c> challenge, no verifier either.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public OAuth2CodeBookSnapshot Snapshot()
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            var records = entriesByValueHash
                .Select(pair => new OAuth2CodeRecord(
                    pair.Value.Id,
                    pair.Key,
                    pair.Value.Issue,
                    (int)Math.Max(0, Math.Ceiling((pair.Value.ExpiresAt - now).TotalSeconds)),
                    pair.Value.IsUsed,
                    [.. pair.Value.TokenIds]))
                .OrderBy(record => IdNumber(record.Id))
                .ToList();

            return new OAuth2CodeBookSnapshot(issuedCount, records);
        }
    }

    /// <summary>
    /// Replaces the book's codes with a snapshot's, each lifetime counted from the injected clock now.
    /// </summary>
    /// <param name="snapshot">The snapshot to restore.</param>
    public void Restore(OAuth2CodeBookSnapshot snapshot)
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            entriesByValueHash.Clear();
            foreach (var record in snapshot.Codes)
            {
                entriesByValueHash[record.ValueSha256] = new CodeEntry(record.Id, record.Issue, now.AddSeconds(record.RemainingSeconds))
                {
                    IsUsed = record.IsUsed,
                    TokenIds = [.. record.TokenIds],
                };
            }

            issuedCount = snapshot.IssuedCount;
        }
    }

    private static string CodeName(string clientId, string codeId) => "client/" + clientId + "/code/" + codeId;

    private static long IdNumber(string id) => long.Parse(id["code-".Length..], System.Globalization.CultureInfo.InvariantCulture);

    // A plain challenge is the verifier itself; held as the S256 of it, it proves the same verifier and reveals none.
    private static OAuth2CodeIssue WithoutPlainVerifier(OAuth2CodeIssue issue) =>
        issue.CodeChallengeMethod == Pkce.Plain
            ? issue with { CodeChallenge = Pkce.Challenge(issue.CodeChallenge), CodeChallengeMethod = Pkce.S256 }
            : issue;

    private static OAuth2CodeRedemption NotRedeemable() => new(OAuth2CodeRedemptionOutcome.NotRedeemable, null, null, []);

    private static OAuth2CodeState StateOf(CodeEntry entry, DateTimeOffset now)
    {
        if (entry.IsUsed)
        {
            return OAuth2CodeState.Used;
        }

        return now >= entry.ExpiresAt ? OAuth2CodeState.Expired : OAuth2CodeState.Pending;
    }

    private static string HashValue(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed class CodeEntry(string id, OAuth2CodeIssue issue, DateTimeOffset expiresAt)
    {
        public string Id { get; } = id;

        public OAuth2CodeIssue Issue { get; } = issue;

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        public bool IsUsed { get; set; }

        public List<string> TokenIds { get; init; } = [];
    }
}
