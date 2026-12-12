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
    private readonly Dictionary<string, (DateTimeOffset ExpiresAt, string Thumbprint, long Order)> _entryByHash = [];
    private readonly int _capacity;
    private long _nextOrder;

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
                return _entryByHash.Count;
            }
        }
    }

    /// <summary>Purges expired entries, then remembers <paramref name="jti" /> unless it is already live or the set is full.</summary>
    /// <param name="jti">The proof's <c>jti</c>.</param>
    /// <param name="expiresAt">When the entry may be forgotten: <c>iat</c> plus the window.</param>
    /// <param name="now">The injected clock's time.</param>
    /// <param name="thumbprint">The RFC 7638 thumbprint of the proof's key, which <see cref="Entries" /> lists; empty when not known.</param>
    /// <returns>What was done.</returns>
    public DpopReplayOutcome TryRemember(string jti, DateTimeOffset expiresAt, DateTimeOffset now, string thumbprint = "")
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(jti)));

        lock (_gate)
        {
            foreach (var expired in _entryByHash.Where(entry => entry.Value.ExpiresAt <= now).Select(entry => entry.Key).ToList())
            {
                _entryByHash.Remove(expired);
            }

            return Insert(key, expiresAt, thumbprint);
        }
    }

    /// <summary>Forgets every remembered <c>jti</c> (a test's reset).</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entryByHash.Clear();
        }
    }

    /// <summary>The remembered entries, oldest first (the order they were remembered in), expired ones not yet purged included.</summary>
    /// <returns>A copy; changing the set afterwards does not change it.</returns>
    public IReadOnlyList<DpopReplayEntry> Entries()
    {
        lock (_gate)
        {
            return [.. _entryByHash.OrderBy(entry => entry.Value.Order).Select(entry => new DpopReplayEntry(entry.Key, entry.Value.ExpiresAt, entry.Value.Thumbprint))];
        }
    }

    /// <summary>Forgets one remembered proof, so a proof with that <c>jti</c> is taken again.</summary>
    /// <param name="jtiHash">The SHA-256 of the <c>jti</c> as hexadecimal, in either case.</param>
    /// <returns><see langword="true" /> when an entry was forgotten.</returns>
    public bool Forget(string jtiHash)
    {
        lock (_gate)
        {
            return _entryByHash.Remove(jtiHash.ToUpperInvariant());
        }
    }

    /// <summary>Makes the set hold exactly <paramref name="entries" />, in their order (a restore).</summary>
    /// <param name="entries">What <see cref="Entries" /> returned.</param>
    public void Replace(IEnumerable<DpopReplayEntry> entries)
    {
        lock (_gate)
        {
            _entryByHash.Clear();

            foreach (var entry in entries)
            {
                _entryByHash[entry.JtiHash] = (entry.ExpiresAt, entry.Thumbprint, _nextOrder++);
            }
        }
    }

    private DpopReplayOutcome Insert(string key, DateTimeOffset expiresAt, string thumbprint)
    {
        if (_entryByHash.ContainsKey(key))
        {
            return DpopReplayOutcome.AlreadySeen;
        }

        if (_entryByHash.Count >= _capacity)
        {
            return DpopReplayOutcome.Full;
        }

        _entryByHash[key] = (expiresAt, thumbprint, _nextOrder++);

        return DpopReplayOutcome.Remembered;
    }
}
