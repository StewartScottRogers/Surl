using System.Security.Cryptography;
using System.Text;

namespace Surl.Dpop;

/// <summary>
/// The <c>jti</c> values of accepted proofs (RFC 9449 section 11.1), per instance: the SHA-256 of each, never the value, with
/// the time it can be forgotten. At its capacity a new proof is refused rather than evicting a live entry.
/// </summary>
public sealed class DpopReplaySet
{
    /// <summary>The default capacity (ADR-0223 decision 3).</summary>
    public const int DefaultCapacity = 10000;

    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _expiryByHash = [];
    private readonly int _capacity;

    /// <summary>Makes an empty set.</summary>
    /// <param name="capacity">The most live entries held, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The capacity is under 1.</exception>
    public DpopReplaySet(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
    }

    /// <summary>The number of remembered entries, expired ones not yet purged included.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _expiryByHash.Count;
            }
        }
    }

    /// <summary>Purges expired entries, then remembers <paramref name="jti" /> unless it is already live or the set is full.</summary>
    /// <param name="jti">The proof's <c>jti</c>.</param>
    /// <param name="expiresAt">When the entry may be forgotten: <c>iat</c> plus the window.</param>
    /// <param name="now">The injected clock's time.</param>
    /// <returns>What was done.</returns>
    public DpopReplayOutcome TryRemember(string jti, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jti)));

        lock (_gate)
        {
            foreach (var expired in _expiryByHash.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToList())
            {
                _expiryByHash.Remove(expired);
            }

            return Insert(key, expiresAt);
        }
    }

    /// <summary>Forgets every remembered <c>jti</c> (a test's reset).</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _expiryByHash.Clear();
        }
    }

    private DpopReplayOutcome Insert(string key, DateTimeOffset expiresAt)
    {
        if (_expiryByHash.ContainsKey(key))
        {
            return DpopReplayOutcome.AlreadySeen;
        }

        if (_expiryByHash.Count >= _capacity)
        {
            return DpopReplayOutcome.Full;
        }

        _expiryByHash[key] = expiresAt;

        return DpopReplayOutcome.Remembered;
    }
}
