using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The refresh tokens the code and device grants hand out (RFC 6749 section 6; ADR-0211, the refresh and expiry decision). A refresh
/// token is opaque, lives <paramref name="lifetimeSeconds"/> on the injected <see cref="TimeProvider"/>, is kept only as a SHA-256, and is
/// rotated: presenting it spends it, so presenting it again is refused.
/// </summary>
/// <param name="timeProvider">The clock a refresh token's lifetime is counted on.</param>
/// <param name="random">Where refresh token values are drawn from.</param>
/// <param name="lifetimeSeconds">The lifetime of a refresh token in whole seconds.</param>
public sealed class OAuth2RefreshTokenBook(TimeProvider timeProvider, IProviderRandom random, int lifetimeSeconds = OAuth2RefreshTokenBook.DefaultLifetimeSeconds)
{
    /// <summary>
    /// How long a refresh token lives unless another lifetime is given, in seconds (ADR-0211: <c>--oauth2-refresh-lifetime</c> defaults to 86400).
    /// </summary>
    public const int DefaultLifetimeSeconds = 86400;

    private const int RefreshTokenByteCount = 32;

    private readonly Dictionary<string, RefreshEntry> entriesByValueHash = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private long issuedCount;

    /// <summary>
    /// Raised after a refresh token is issued (<see cref="OAuth2BookChangeKind.Written"/>) and after one is spent or revoked
    /// (<see cref="OAuth2BookChangeKind.Deleted"/>), named <c>client/&lt;id&gt;/refresh/&lt;refresh token id&gt;</c>; never a value.
    /// </summary>
    public event Action<OAuth2BookChange>? Changed;

    /// <summary>
    /// Issues a refresh token whose value is drawn from the provider's random source: 32 bytes in base64url.
    /// </summary>
    /// <param name="clientId">The client the refresh token is for.</param>
    /// <param name="subject">Who the refresh token stands for.</param>
    /// <param name="scope">The scope granted, or <see langword="null"/>.</param>
    /// <param name="keyThumbprint">The thumbprint of the DPoP key a public client's refresh token is bound to (RFC 9449 section 5), or <see langword="null"/> for an unbound one.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The refresh token, with its value.</returns>
    public OAuth2IssuedRefreshToken Issue(string clientId, string subject, string? scope, string? keyThumbprint = null, long? exchangeId = null)
    {
        var value = Convert.ToBase64String(random.NextBytes(ProviderRandomKind.RefreshToken, RefreshTokenByteCount))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string id;
        lock (gate)
        {
            id = "refresh-" + (++issuedCount).ToString(System.Globalization.CultureInfo.InvariantCulture);
            entriesByValueHash[HashValue(value)] = new RefreshEntry(
                id, clientId, subject, scope, timeProvider.GetUtcNow().AddSeconds(lifetimeSeconds), IsSpentOrRevoked: false, keyThumbprint);
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, NameOf(clientId, id), exchangeId));

        return new OAuth2IssuedRefreshToken(id, value);
    }

    /// <summary>
    /// Presents a refresh token (RFC 6749 section 6). A live one of this client is spent. A scope asked for must be among the scope
    /// granted, and when it is not the refresh token stays live.
    /// </summary>
    /// <param name="value">The refresh token as the client sent it.</param>
    /// <param name="clientId">The authenticated client presenting it.</param>
    /// <param name="requestedScope">The scope asked for, or <see langword="null"/> to keep the scope granted.</param>
    /// <param name="proofThumbprint">The thumbprint of the key of the DPoP proof sent with the request, or <see langword="null"/> when none was; a refresh token bound to a key is invalid without a proof by that key, and is not spent by one.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>Whether it was spent and, if so, who it stood for and with what scope.</returns>
    public OAuth2RefreshRedemption Redeem(string value, string clientId, string? requestedScope, string? proofThumbprint = null, long? exchangeId = null)
    {
        string id;
        OAuth2RefreshRedemption redemption;
        lock (gate)
        {
            var key = HashValue(value);
            if (!entriesByValueHash.TryGetValue(key, out var entry) || !IsLiveFor(entry, clientId) || !IsPresentedByItsKey(entry, proofThumbprint))
            {
                return OAuth2RefreshRedemption.Invalid;
            }

            if (requestedScope is not null && !IsWithin(requestedScope, entry.Scope))
            {
                return OAuth2RefreshRedemption.ScopeExceeded;
            }

            entriesByValueHash[key] = entry with { IsSpentOrRevoked = true };
            id = entry.Id;
            redemption = new OAuth2RefreshRedemption(OAuth2RefreshOutcome.Redeemed, entry.Subject, entry.Scope);
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Deleted, NameOf(clientId, id), exchangeId));

        return redemption;
    }

    /// <summary>
    /// Revokes a refresh token by its id.
    /// </summary>
    /// <param name="refreshTokenId">The id <see cref="OAuth2IssuedRefreshToken.Id"/> gave.</param>
    /// <returns><see langword="false"/> when the book holds no refresh token of that id.</returns>
    public bool Revoke(string refreshTokenId)
    {
        string clientId;
        lock (gate)
        {
            var match = entriesByValueHash.FirstOrDefault(pair => pair.Value.Id == refreshTokenId);
            if (match.Value is null)
            {
                return false;
            }

            entriesByValueHash[match.Key] = match.Value with { IsSpentOrRevoked = true };
            clientId = match.Value.ClientId;
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Deleted, NameOf(clientId, refreshTokenId)));

        return true;
    }

    /// <summary>
    /// Drops every refresh token and starts numbering ids again.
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
    /// Takes the book as it stands, each refresh token with what remains of its lifetime and never a value.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public OAuth2RefreshTokenBookSnapshot Snapshot()
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            var records = entriesByValueHash
                .Select(pair => new OAuth2RefreshTokenRecord(
                    pair.Value.Id,
                    pair.Key,
                    pair.Value.ClientId,
                    pair.Value.Subject,
                    pair.Value.Scope,
                    (int)Math.Max(0, Math.Ceiling((pair.Value.ExpiresAt - now).TotalSeconds)),
                    pair.Value.IsSpentOrRevoked,
                    pair.Value.KeyThumbprint))
                .OrderBy(record => IdNumber(record.Id))
                .ToList();

            return new OAuth2RefreshTokenBookSnapshot(issuedCount, records);
        }
    }

    /// <summary>
    /// Replaces the book's refresh tokens with a snapshot's, each lifetime counted from the injected clock now.
    /// </summary>
    /// <param name="snapshot">The snapshot to restore.</param>
    public void Restore(OAuth2RefreshTokenBookSnapshot snapshot)
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            entriesByValueHash.Clear();
            foreach (var record in snapshot.RefreshTokens)
            {
                entriesByValueHash[record.ValueSha256] = new RefreshEntry(
                    record.Id, record.ClientId, record.Subject, record.Scope, now.AddSeconds(record.RemainingSeconds), record.IsSpentOrRevoked, record.KeyThumbprint);
            }

            issuedCount = snapshot.IssuedCount;
        }
    }

    private static long IdNumber(string id) => long.Parse(id["refresh-".Length..], System.Globalization.CultureInfo.InvariantCulture);

    private static string NameOf(string clientId, string refreshTokenId) => "client/" + clientId + "/refresh/" + refreshTokenId;

    private static bool IsWithin(string requestedScope, string? grantedScope) =>
        grantedScope is not null && requestedScope.Split(' ').All(grantedScope.Split(' ').Contains);

    // A refresh token bound to a key (RFC 9449 section 5) is redeemed only with a proof by that key; an unbound one needs none.
    private static bool IsPresentedByItsKey(RefreshEntry entry, string? proofThumbprint) =>
        entry.KeyThumbprint is null || string.Equals(entry.KeyThumbprint, proofThumbprint, StringComparison.Ordinal);

    private bool IsLiveFor(RefreshEntry entry, string clientId) =>
        entry.ClientId == clientId && !entry.IsSpentOrRevoked && timeProvider.GetUtcNow() < entry.ExpiresAt;

    private static string HashValue(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed record RefreshEntry(string Id, string ClientId, string Subject, string? Scope, DateTimeOffset ExpiresAt, bool IsSpentOrRevoked, string? KeyThumbprint);
}
