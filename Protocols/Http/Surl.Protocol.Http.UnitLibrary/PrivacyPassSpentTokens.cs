namespace Surl.Protocol.Http;

/// <summary>What <see cref="PrivacyPassSpentTokens.Spend"/> did with a nonce.</summary>
public enum PrivacyPassSpendOutcome
{
    /// <summary>The nonce was new and is now remembered.</summary>
    Spent,

    /// <summary>The nonce was already remembered; nothing changed.</summary>
    AlreadySpent,

    /// <summary>The nonce was new but the set holds <see cref="PrivacyPassSpentTokens.Capacity"/> nonces; nothing changed.</summary>
    Full,
}

/// <summary>
/// The nonces of the Privacy Pass tokens one origin has accepted (ADR-0224 decision 4, RFC 9577 section 2.2.3's double-spend prevention):
/// one set per instance, held in memory and never shared, capped so a flood cannot grow it without end. A full set refuses a new nonce rather
/// than forgetting an old one, because forgetting one would let its token be spent twice. Nothing here is static.
/// </summary>
public sealed class PrivacyPassSpentTokens
{
    /// <summary>The most nonces remembered.</summary>
    public const int Capacity = 100_000;

    private readonly Lock _lock = new();
    private readonly HashSet<string> _remembered = new(StringComparer.Ordinal);
    private readonly List<string> _inOrder = [];

    /// <summary>How many nonces are remembered.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _inOrder.Count;
            }
        }
    }

    /// <summary>The remembered nonces as upper-case hexadecimal, oldest first. Never put in an event or an answer; a test reads it through the instance's store.</summary>
    public IReadOnlyList<string> Nonces()
    {
        lock (_lock)
        {
            return [.. _inOrder];
        }
    }

    /// <summary>Remembers a nonce unless it is already remembered or the set is full, as one step.</summary>
    /// <param name="nonce">The token's nonce.</param>
    /// <returns>What was done.</returns>
    public PrivacyPassSpendOutcome Spend(ReadOnlySpan<byte> nonce)
    {
        var key = Convert.ToHexString(nonce);
        lock (_lock)
        {
            if (_remembered.Contains(key))
            {
                return PrivacyPassSpendOutcome.AlreadySpent;
            }

            if (_inOrder.Count >= Capacity)
            {
                return PrivacyPassSpendOutcome.Full;
            }

            _remembered.Add(key);
            _inOrder.Add(key);

            return PrivacyPassSpendOutcome.Spent;
        }
    }

    /// <summary>Forgets one nonce, so its token can be spent again.</summary>
    /// <param name="nonce">The nonce as hexadecimal, in either case.</param>
    /// <returns><see langword="true"/> when it was remembered.</returns>
    public bool Forget(string nonce)
    {
        ArgumentNullException.ThrowIfNull(nonce);
        var key = nonce.ToUpperInvariant();
        lock (_lock)
        {
            var wasRemembered = _remembered.Remove(key);
            _inOrder.Remove(key);

            return wasRemembered;
        }
    }

    /// <summary>Makes the set hold exactly these nonces, in this order, as a restore does.</summary>
    /// <param name="nonces">Nonces as <see cref="Nonces"/> wrote them, oldest first.</param>
    public void Replace(IReadOnlyList<string> nonces)
    {
        ArgumentNullException.ThrowIfNull(nonces);
        lock (_lock)
        {
            _remembered.Clear();
            _inOrder.Clear();
            foreach (var nonce in nonces)
            {
                _remembered.Add(nonce);
                _inOrder.Add(nonce);
            }
        }
    }

    /// <summary>Forgets every nonce, as a reset does.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _remembered.Clear();
            _inOrder.Clear();
        }
    }
}
