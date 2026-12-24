using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

/// <summary>
/// The write locks of one server instance (RFC 4918 sections 6 and 7, ADR-0213 decision 7). Timeouts run on the injected
/// <see cref="TimeProvider"/> and tokens come from the injected <see cref="IIdentifierRandom"/>, so a test that sets the
/// clock and the seed gets the same answer each run. Nothing is static; safe for concurrent use.
/// </summary>
/// <remarks>
/// A resource is keyed as in <see cref="WebDavState"/>. An expired lock is dropped whenever the table is next looked at.
/// </remarks>
public sealed class WebDavLockTable
{
    /// <summary>The longest timeout granted, in seconds.</summary>
    public const int MaxSeconds = 3600;

    /// <summary>The timeout granted when the request names none, in seconds.</summary>
    public const int DefaultSeconds = 600;

    /// <summary>The most locks held at once.</summary>
    public const int MaxLocks = 10_000;

    private readonly Lock gate = new();
    private readonly List<WebDavLock> locks = [];
    private readonly TimeProvider timeProvider;
    private readonly IIdentifierRandom random;

    internal WebDavLockTable(TimeProvider timeProvider, IIdentifierRandom random)
    {
        this.timeProvider = timeProvider;
        this.random = random;
    }

    /// <summary>
    /// Raised after a lock is made or refreshed (<see cref="WebDavChangeKind.Written"/>) and after one is released, expires or is
    /// dropped (<see cref="WebDavChangeKind.Deleted"/>), naming the resource only: never a token. It is raised while the table's
    /// lock is held, so a handler must neither block nor wait for another thread.
    /// </summary>
    public event Action<WebDavStateChange> Changed = delegate { };

    /// <summary>The instant of the injected clock.</summary>
    public DateTimeOffset Now => timeProvider.GetUtcNow();

    /// <summary>
    /// Makes a lock unless it conflicts with one held (an exclusive lock conflicts with every other lock on the same
    /// resource, an ancestor reaching it or a descendant it reaches; two shared locks do not).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="exclusive">Whether the lock is exclusive.</param>
    /// <param name="deep">Whether it reaches everything under a collection.</param>
    /// <param name="ownerXml">The serialized <c>owner</c> element or <see langword="null"/>.</param>
    /// <param name="account">The account that asks, or <see langword="null"/>.</param>
    /// <param name="seconds">The timeout granted.</param>
    /// <param name="granted">The new lock when the answer is <see cref="WebDavLockGrant.Granted"/>.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>Whether it was made.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public WebDavLockGrant TryGrant(string key, bool exclusive, bool deep, string? ownerXml, string? account, int seconds, out WebDavLock? granted, long? exchangeId = null) =>
        TryGrant(key, exclusive, deep, ownerXml, account, seconds, out granted, out _, exchangeId);

    /// <summary>
    /// Makes a lock as <see cref="TryGrant(string, bool, bool, string?, string?, int, out WebDavLock?, long?)"/> does and, when it
    /// conflicts, names every lock held that it conflicts with.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="exclusive">Whether the lock is exclusive.</param>
    /// <param name="deep">Whether it reaches everything under a collection.</param>
    /// <param name="ownerXml">The serialized <c>owner</c> element or <see langword="null"/>.</param>
    /// <param name="account">The account that asks, or <see langword="null"/>.</param>
    /// <param name="seconds">The timeout granted.</param>
    /// <param name="granted">The new lock when the answer is <see cref="WebDavLockGrant.Granted"/>.</param>
    /// <param name="conflicting">The locks in the way, oldest first, when the answer is <see cref="WebDavLockGrant.Conflict"/>; otherwise empty.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>Whether it was made.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public WebDavLockGrant TryGrant(string key, bool exclusive, bool deep, string? ownerXml, string? account, int seconds, out WebDavLock? granted, out IReadOnlyList<WebDavLock> conflicting, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (gate)
        {
            DropExpired();
            granted = null;
            conflicting = [.. locks.Where(held => Conflicts(held, key, exclusive, deep))];
            if (conflicting.Count > 0)
            {
                return WebDavLockGrant.Conflict;
            }

            if (locks.Count >= MaxLocks)
            {
                return WebDavLockGrant.TooMany;
            }

            granted = new WebDavLock(NewToken(), key, exclusive, deep, ownerXml, account, Now.AddSeconds(seconds));
            locks.Add(granted);
            Changed(new WebDavStateChange(WebDavChangeKind.Written, key, exchangeId));
            return WebDavLockGrant.Granted;
        }
    }

    /// <summary>
    /// Gives the lock of a resource that one of the tokens names a fresh timeout from now (section 9.10.2).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="tokens">The tokens the request submitted.</param>
    /// <param name="seconds">The timeout.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The refreshed lock; <see langword="null"/> when no lock on or reaching the resource has one of the tokens.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public WebDavLock? Refresh(string key, IReadOnlyCollection<string> tokens, int seconds, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(tokens);
        lock (gate)
        {
            DropExpired();
            int at = locks.FindIndex(held => tokens.Contains(held.Token) && Covers(held, key));
            if (at < 0)
            {
                return null;
            }

            locks[at] = locks[at] with { Expires = Now.AddSeconds(seconds) };
            Changed(new WebDavStateChange(WebDavChangeKind.Written, locks[at].Key, exchangeId));
            return locks[at];
        }
    }

    /// <summary>
    /// Releases the lock a token names, when it is on or reaches the resource (section 9.11).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="token">The token.</param>
    /// <param name="account">The account that asks, or <see langword="null"/>.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>What became of it.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public WebDavUnlock Release(string key, string token, string? account, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(token);
        lock (gate)
        {
            DropExpired();
            int at = locks.FindIndex(held => held.Token == token && Covers(held, key));
            if (at < 0)
            {
                return WebDavUnlock.NoSuchLock;
            }

            if (locks[at].Account != account)
            {
                return WebDavUnlock.NotYours;
            }

            Remove(locks[at], exchangeId);
            return WebDavUnlock.Released;
        }
    }

    /// <summary>
    /// Releases the lock a token names wherever it is, whoever made it: how a test frees a lock that is stuck without waiting
    /// for its timeout.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether a live lock had that token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
    public bool ReleaseByToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        lock (gate)
        {
            DropExpired();
            WebDavLock? held = locks.Find(candidate => candidate.Token == token);
            if (held is null)
            {
                return false;
            }

            Remove(held, null);
            return true;
        }
    }

    /// <summary>
    /// The live locks on a resource or reaching it from a collection above.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The locks, oldest first; empty when none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public IReadOnlyList<WebDavLock> LocksCovering(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (gate)
        {
            DropExpired();
            return [.. locks.Where(held => Covers(held, key))];
        }
    }

    /// <summary>
    /// The live locks a write must submit the token of (section 7.4 and 7.5).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="kind">What the write does.</param>
    /// <returns>The locks, oldest first; empty when none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public IReadOnlyList<WebDavLock> LocksBlocking(string key, WebDavWriteKind kind)
    {
        ArgumentNullException.ThrowIfNull(key);
        string? parent = ParentOf(key);
        lock (gate)
        {
            DropExpired();
            return
            [
                .. locks.Where(held =>
                    Covers(held, key)
                    || (kind == WebDavWriteKind.RemovesTree && IsUnder(held.Key, key))
                    || (kind != WebDavWriteKind.ChangesResource && parent is not null && Covers(held, parent))),
            ];
        }
    }

    /// <summary>
    /// Every live lock, oldest first.
    /// </summary>
    /// <returns>The locks.</returns>
    public IReadOnlyList<WebDavLock> All()
    {
        lock (gate)
        {
            DropExpired();
            return [.. locks];
        }
    }

    /// <summary>
    /// Drops the locks of a resource and of everything under it.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="exchangeId">The exchange that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    public void DropTree(string key, long? exchangeId = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (gate)
        {
            DropExpired();
            foreach (WebDavLock held in locks.Where(held => held.Key == key || IsUnder(held.Key, key)).ToList())
            {
                Remove(held, exchangeId);
            }
        }
    }

    internal void Reset()
    {
        lock (gate)
        {
            locks.Clear();
        }
    }

    internal IReadOnlyList<WebDavLock> Snapshot()
    {
        lock (gate)
        {
            return [.. locks.OrderBy(held => held.Key, StringComparer.Ordinal).ThenBy(held => held.Token, StringComparer.Ordinal)];
        }
    }

    internal void Restore(IReadOnlyList<WebDavLock>? snapshot)
    {
        lock (gate)
        {
            locks.Clear();
            locks.AddRange(snapshot ?? []);
            DropExpired();
        }
    }

    private static bool Covers(WebDavLock held, string key) => held.Key == key || (held.IsDeep && IsUnder(key, held.Key));

    private static bool Conflicts(WebDavLock held, string key, bool exclusive, bool deep) =>
        (held.IsExclusive || exclusive)
        && (Covers(held, key) || (deep && IsUnder(held.Key, key)));

    internal static bool IsUnder(string key, string ancestor) => key.StartsWith(ancestor.TrimEnd('/') + "/", StringComparison.Ordinal) && key != ancestor;

    private static string? ParentOf(string key)
    {
        int slash = key.LastIndexOf('/');
        return key == "/" ? null : slash == 0 ? "/" : key[..slash];
    }

    private void DropExpired()
    {
        DateTimeOffset now = Now;
        foreach (WebDavLock held in locks.Where(held => held.Expires <= now).ToList())
        {
            Remove(held, null);
        }
    }

    private void Remove(WebDavLock held, long? exchangeId)
    {
        locks.Remove(held);
        Changed(new WebDavStateChange(WebDavChangeKind.Deleted, held.Key, exchangeId));
    }

    private string NewToken()
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return "urn:uuid:" + new Guid(bytes, bigEndian: true).ToString("D");
    }
}
