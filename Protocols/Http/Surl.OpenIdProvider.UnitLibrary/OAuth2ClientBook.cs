using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The clients that may ask for a token: each id with the SHA-256 of its secret, never the secret
/// (ADR-0211, decision 3). A secret is compared in constant time, and an unknown id costs the same
/// comparison, so the time does not say which of the two was wrong.
/// </summary>
public sealed class OAuth2ClientBook
{
    private readonly Dictionary<string, byte[]> secretHashes = new(StringComparer.Ordinal);
    private readonly object gate = new();

    /// <summary>
    /// Adds a client.
    /// </summary>
    /// <param name="id">The client id, compared ordinally.</param>
    /// <param name="secret">The client's secret.</param>
    /// <returns><see langword="false"/> when a client of that id is already in the book.</returns>
    public bool Add(string id, string secret)
    {
        lock (gate)
        {
            return secretHashes.TryAdd(id, HashSecret(secret));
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

    private static byte[] HashSecret(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}