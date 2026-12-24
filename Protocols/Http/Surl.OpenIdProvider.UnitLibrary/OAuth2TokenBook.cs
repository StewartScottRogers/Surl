using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The tokens the provider has issued (ADR-0211, decisions 3 and 6). It keeps the SHA-256 of a value,
/// never the value, so a snapshot holds no usable secret. Every expiry comes from the injected
/// <see cref="TimeProvider"/>, and every value from the injected <see cref="IProviderRandom"/>.
/// </summary>
public sealed class OAuth2TokenBook(TimeProvider timeProvider, IProviderRandom random)
{
    private const int TokenValueByteCount = 32;

    private readonly Dictionary<string, TokenEntry> entriesByValueHash = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private long issuedCount;

    /// <summary>
    /// Tells whoever watches that a token was issued or revoked. The change names the client and the token id, never the value.
    /// </summary>
    public event Action<OAuth2BookChange>? Changed;

    /// <summary>
    /// Issues a token whose value is drawn from the provider's random source: 32 bytes in base64url.
    /// </summary>
    /// <param name="clientId">The client the token is for.</param>
    /// <param name="subject">Who the token stands for.</param>
    /// <param name="scope">The scope granted, or <see langword="null"/>.</param>
    /// <param name="lifetimeSeconds">The lifetime in whole seconds.</param>
    /// <param name="keyThumbprint">The thumbprint of the DPoP key the token is bound to (RFC 9449 section 6.1), or <see langword="null"/> for a Bearer token.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The issued token, with its value.</returns>
    public OAuth2IssuedToken Issue(string clientId, string subject, string? scope, int lifetimeSeconds, string? keyThumbprint = null, long? exchangeId = null) =>
        Seed(EncodeBase64Url(random.NextBytes(ProviderRandomKind.AccessToken, TokenValueByteCount)), clientId, subject, scope, lifetimeSeconds, keyThumbprint, exchangeId);

    /// <summary>
    /// Puts a token of a chosen value into the book, so a test can use a known token. A value already
    /// held is replaced.
    /// </summary>
    /// <param name="value">The token's value.</param>
    /// <param name="clientId">The client the token is for.</param>
    /// <param name="subject">Who the token stands for.</param>
    /// <param name="scope">The scope granted, or <see langword="null"/>.</param>
    /// <param name="lifetimeSeconds">The lifetime in whole seconds, counted from the injected clock now.</param>
    /// <param name="keyThumbprint">The thumbprint of the DPoP key the token is bound to, or <see langword="null"/> for a Bearer token.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The token as seeded.</returns>
    public OAuth2IssuedToken Seed(string value, string clientId, string subject, string? scope, int lifetimeSeconds, string? keyThumbprint = null, long? exchangeId = null)
    {
        OAuth2IssuedToken issued;
        lock (gate)
        {
            var id = "token-" + (++issuedCount).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var expiresAt = timeProvider.GetUtcNow().AddSeconds(lifetimeSeconds);
            entriesByValueHash[HashValue(value)] = new TokenEntry(id, clientId, subject, scope, expiresAt, IsRevoked: false, keyThumbprint);
            issued = new OAuth2IssuedToken(id, value, clientId, subject, scope, lifetimeSeconds, keyThumbprint);
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, TokenName(clientId, issued.Id), exchangeId));

        return issued;
    }

    /// <summary>
    /// Says whether a token is live. A token is expired from the instant the clock reaches its expiry.
    /// </summary>
    /// <param name="value">The token value presented.</param>
    /// <returns>What the book knows of the token.</returns>
    public OAuth2TokenState Check(string value) => Lookup(value).State;

    /// <summary>
    /// Says whether a token is live, and who it stands for when the book has held it.
    /// </summary>
    /// <param name="value">The token value presented.</param>
    /// <returns>The state and, unless the token is unknown, its principal.</returns>
    public OAuth2TokenLookup Lookup(string value)
    {
        lock (gate)
        {
            if (!entriesByValueHash.TryGetValue(HashValue(value), out var entry))
            {
                return new OAuth2TokenLookup(OAuth2TokenState.Unknown, null);
            }

            var principal = new OAuth2Principal(entry.Subject, entry.ClientId, entry.Scope);
            if (entry.IsRevoked)
            {
                return new OAuth2TokenLookup(OAuth2TokenState.Revoked, principal, entry.KeyThumbprint);
            }

            var state = timeProvider.GetUtcNow() >= entry.ExpiresAt ? OAuth2TokenState.Expired : OAuth2TokenState.Live;

            return new OAuth2TokenLookup(state, principal, entry.KeyThumbprint);
        }
    }

    /// <summary>
    /// Revokes a token by its id.
    /// </summary>
    /// <param name="tokenId">The id <see cref="OAuth2IssuedToken.Id"/> gave.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns><see langword="false"/> when the book holds no token of that id.</returns>
    public bool Revoke(string tokenId, long? exchangeId = null)
    {
        string clientId;
        lock (gate)
        {
            var match = entriesByValueHash.FirstOrDefault(pair => pair.Value.Id == tokenId);
            if (match.Value is null)
            {
                return false;
            }

            entriesByValueHash[match.Key] = match.Value with { IsRevoked = true };
            clientId = match.Value.ClientId;
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Deleted, TokenName(clientId, tokenId), exchangeId));

        return true;
    }

    /// <summary>
    /// Drops every token and starts numbering ids again.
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
    /// Takes the book as it stands, each token with what remains of its lifetime.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public OAuth2TokenBookSnapshot Snapshot()
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            var records = entriesByValueHash
                .Select(pair => new OAuth2TokenRecord(
                    pair.Value.Id,
                    pair.Key,
                    pair.Value.ClientId,
                    pair.Value.Subject,
                    pair.Value.Scope,
                    (int)Math.Max(0, Math.Ceiling((pair.Value.ExpiresAt - now).TotalSeconds)),
                    pair.Value.IsRevoked,
                    pair.Value.KeyThumbprint))
                .OrderBy(record => record.Id, StringComparer.Ordinal)
                .ToList();

            return new OAuth2TokenBookSnapshot(issuedCount, records);
        }
    }

    /// <summary>
    /// Replaces the book's tokens with a snapshot's, each lifetime counted from the injected clock now.
    /// </summary>
    /// <param name="snapshot">The snapshot to restore.</param>
    public void Restore(OAuth2TokenBookSnapshot snapshot)
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();
            entriesByValueHash.Clear();
            foreach (var record in snapshot.Tokens)
            {
                entriesByValueHash[record.ValueSha256] = new TokenEntry(
                    record.Id, record.ClientId, record.Subject, record.Scope, now.AddSeconds(record.RemainingSeconds), record.IsRevoked, record.KeyThumbprint);
            }

            issuedCount = snapshot.IssuedCount;
        }
    }

    private static string TokenName(string clientId, string tokenId) => "client/" + clientId + "/token/" + tokenId;

    private static string HashValue(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string EncodeBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record TokenEntry(string Id, string ClientId, string Subject, string? Scope, DateTimeOffset ExpiresAt, bool IsRevoked, string? KeyThumbprint);
}
