using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The clients that may ask for a token: each id with the SHA-256 of its secret, never the secret
/// (ADR-0211, decision 3). A secret is compared in constant time, and an unknown id costs the same
/// comparison, so the time does not say which of the two was wrong. The clients given at start are kept
/// by <see cref="Reset"/>; the ones added since are dropped.
/// </summary>
public sealed class OAuth2ClientBook
{
    private readonly Dictionary<string, byte[]> secretHashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> startedSecretHashes = new(StringComparer.Ordinal);
    private readonly HashSet<string> publicIds = new(StringComparer.Ordinal);
    private readonly HashSet<(string ClientId, string RedirectUri)> redirectUris = [];
    private readonly object gate = new();

    /// <summary>
    /// Tells whoever watches that a client was added or removed. The change names the client and never its secret.
    /// </summary>
    public event Action<OAuth2BookChange>? Changed;

    /// <summary>
    /// Adds a client.
    /// </summary>
    /// <param name="id">The client id, compared ordinally.</param>
    /// <param name="secret">The client's secret.</param>
    /// <returns><see langword="false"/> when a client of that id is already in the book.</returns>
    public bool Add(string id, string secret)
    {
        bool added;
        lock (gate)
        {
            added = !publicIds.Contains(id) && secretHashes.TryAdd(id, HashSecret(secret));
        }

        if (added)
        {
            Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, ClientName(id)));
        }

        return added;
    }

    /// <summary>
    /// Removes a client, so it can no longer authenticate. Tokens it was issued stay until they expire or are revoked.
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <returns><see langword="false"/> when the book holds no client of that id.</returns>
    public bool Remove(string id)
    {
        bool removed;
        lock (gate)
        {
            removed = secretHashes.Remove(id) | publicIds.Remove(id);
            redirectUris.RemoveWhere(registration => registration.ClientId == id);
        }

        if (removed)
        {
            Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Deleted, ClientName(id)));
        }

        return removed;
    }

    /// <summary>
    /// Lists the ids of the clients held, which is all the book will say of them.
    /// </summary>
    /// <returns>The ids in ordinal order.</returns>
    public IReadOnlyList<string> Ids()
    {
        lock (gate)
        {
            return [.. secretHashes.Keys.Concat(publicIds).Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// Adds a public client: one with no secret, for the code grant with PKCE (ADR-0211, decision 4). Public clients and redirect
    /// URIs are what the options give at start, so <see cref="Reset"/> and snapshots leave them as they are.
    /// </summary>
    /// <param name="id">The client id, compared ordinally.</param>
    /// <returns><see langword="false"/> when a client of that id is already in the book.</returns>
    public bool AddPublic(string id)
    {
        bool added;
        lock (gate)
        {
            added = !secretHashes.ContainsKey(id) && publicIds.Add(id);
        }

        if (added)
        {
            Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, ClientName(id)));
        }

        return added;
    }

    /// <summary>
    /// Says whether a client is a public one.
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <returns><see langword="true"/> for a client added with <see cref="AddPublic"/>.</returns>
    public bool IsPublic(string id)
    {
        lock (gate)
        {
            return publicIds.Contains(id);
        }
    }

    /// <summary>
    /// Says whether a client, confidential or public, is in the book.
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <returns><see langword="true"/> when the book holds the client.</returns>
    public bool IsKnown(string id)
    {
        lock (gate)
        {
            return secretHashes.ContainsKey(id) || publicIds.Contains(id);
        }
    }

    /// <summary>
    /// Registers a redirect URI for a client (RFC 6749 section 3.1.2.2).
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <param name="redirectUri">The URI, which an authorize request must repeat exactly.</param>
    /// <returns><see langword="false"/> for a client not in the book or a URI already registered for it.</returns>
    public bool AddRedirectUri(string id, string redirectUri)
    {
        lock (gate)
        {
            return (secretHashes.ContainsKey(id) || publicIds.Contains(id)) && redirectUris.Add((id, redirectUri));
        }
    }

    /// <summary>
    /// Says whether a redirect URI is one registered for a client, compared exactly (RFC 6749 section 3.1.2.3).
    /// </summary>
    /// <param name="id">The client id.</param>
    /// <param name="redirectUri">The URI presented.</param>
    /// <returns><see langword="true"/> only for an exact, ordinal match.</returns>
    public bool IsRegisteredRedirectUri(string id, string redirectUri)
    {
        lock (gate)
        {
            return redirectUris.Contains((id, redirectUri));
        }
    }

    /// <summary>
    /// Judges a client's credentials.
    /// </summary>
    /// <param name="id">The client id presented.</param>
    /// <param name="secret">The secret presented.</param>
    /// <returns><see langword="true"/> when the client is in the book and the secret is its own.</returns>
    public bool Authenticate(string id, string secret)
    {
        bool known;
        byte[]? storedHash;
        lock (gate)
        {
            known = secretHashes.TryGetValue(id, out storedHash);
        }

        var sameSecret = CryptographicOperations.FixedTimeEquals(HashSecret(secret), storedHash ?? new byte[SHA256.HashSizeInBytes]);

        return known && sameSecret;
    }

    /// <summary>
    /// Takes the clients held now as the ones given at start, which <see cref="Reset"/> goes back to.
    /// </summary>
    public void KeepAsStarted()
    {
        lock (gate)
        {
            Copy(secretHashes, startedSecretHashes);
        }
    }

    /// <summary>
    /// Goes back to the clients given at start, dropping every client added since.
    /// </summary>
    public void Reset()
    {
        lock (gate)
        {
            Copy(startedSecretHashes, secretHashes);
        }
    }

    /// <summary>
    /// Takes the book as it stands: each client with the SHA-256 of its secret.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public OAuth2ClientBookSnapshot Snapshot()
    {
        lock (gate)
        {
            return new OAuth2ClientBookSnapshot(
                [.. secretHashes
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new OAuth2ClientRecord(pair.Key, Convert.ToHexStringLower(pair.Value)))]);
        }
    }

    /// <summary>
    /// Replaces the book's clients with a snapshot's. The clients given at start stay what <see cref="Reset"/> goes back to.
    /// </summary>
    /// <param name="snapshot">The snapshot to restore.</param>
    public void Restore(OAuth2ClientBookSnapshot snapshot)
    {
        lock (gate)
        {
            secretHashes.Clear();
            foreach (var client in snapshot.Clients)
            {
                secretHashes[client.Id] = Convert.FromHexString(client.SecretSha256);
            }
        }
    }

    private static void Copy(Dictionary<string, byte[]> from, Dictionary<string, byte[]> to)
    {
        to.Clear();
        foreach (var pair in from)
        {
            to[pair.Key] = pair.Value;
        }
    }

    private static string ClientName(string id) => "client/" + id;

    private static byte[] HashSecret(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}
