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

    private readonly Dictionary<string, CodeEntry> entriesByValueHash = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private long issuedCount;

    /// <summary>
    /// Issues a code bound to what the authorize request named.
    /// </summary>
    /// <param name="issue">What the code is bound to.</param>
    /// <returns>The code, with its value.</returns>
    public OAuth2IssuedCode Issue(OAuth2CodeIssue issue)
    {
        var value = Convert.ToBase64String(random.NextBytes(ProviderRandomKind.AuthorizationCode, CodeValueByteCount))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        lock (gate)
        {
            var id = "code-" + (++issuedCount).ToString(System.Globalization.CultureInfo.InvariantCulture);
            entriesByValueHash[HashValue(value)] = new CodeEntry(id, issue, timeProvider.GetUtcNow().AddSeconds(CodeLifetimeSeconds));

            return new OAuth2IssuedCode(id, value);
        }
    }

    /// <summary>
    /// Presents a code. A live code of this client becomes used whatever the rest of the exchange finds, so a wrong verifier
    /// burns it; a used code reports the tokens it made.
    /// </summary>
    /// <param name="value">The code presented.</param>
    /// <param name="clientId">The client presenting it.</param>
    /// <returns>What was found.</returns>
    public OAuth2CodeRedemption Redeem(string value, string clientId)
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
                .OrderBy(entry => long.Parse(entry.Id["code-".Length..], System.Globalization.CultureInfo.InvariantCulture))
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

        public List<string> TokenIds { get; } = [];
    }
}
