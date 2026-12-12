using Surl.Jose;

namespace Surl.Dpop;

/// <summary>
/// The server nonces of RFC 9449 sections 8 and 9: 16 bytes from <see cref="IDpopRandom" /> as 22 characters of base64url,
/// issued on first demand and living a lifetime on the injected clock. Only the current nonce of a label is accepted.
/// </summary>
public sealed class DpopNonceSource
{
    private const int NonceBytes = 16;

    private readonly object _gate = new();
    private readonly Dictionary<DpopNonceLabel, (string Value, DateTimeOffset ExpiresAt)> _current = [];
    private readonly IDpopRandom _random;
    private readonly TimeProvider _time;
    private readonly TimeSpan _lifetime;
    private long _issuedCount;

    /// <summary>Makes a source with no nonce issued.</summary>
    /// <param name="random">The randomness.</param>
    /// <param name="time">The clock a nonce's lifetime runs on.</param>
    /// <param name="lifetimeSeconds">How long a nonce is current, 1 to 86400 seconds.</param>
    /// <exception cref="ArgumentOutOfRangeException">The lifetime is outside 1 to 86400.</exception>
    public DpopNonceSource(IDpopRandom random, TimeProvider time, int lifetimeSeconds = 300)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lifetimeSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lifetimeSeconds, 86400);
        _random = random;
        _time = time;
        _lifetime = TimeSpan.FromSeconds(lifetimeSeconds);
    }

    /// <summary>How long a nonce is current.</summary>
    public TimeSpan Lifetime => _lifetime;

    /// <summary>How many nonces were issued since the last <see cref="Reset" />.</summary>
    public long IssuedCount
    {
        get
        {
            lock (_gate)
            {
                return _issuedCount;
            }
        }
    }

    /// <summary>The label's current nonce, issuing the next one when none was issued or the last one has lived its lifetime.</summary>
    /// <param name="label">The stream.</param>
    /// <returns>The nonce, 22 base64url characters.</returns>
    public string Current(DpopNonceLabel label)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();

            if (_current.TryGetValue(label, out var held) && held.ExpiresAt > now)
            {
                return held.Value;
            }

            Span<byte> bytes = stackalloc byte[NonceBytes];
            _random.Fill(label, bytes);
            var value = Base64Url.Encode(bytes);
            _current[label] = (value, now + _lifetime);
            _issuedCount++;

            return value;
        }
    }

    /// <summary>Whether <paramref name="nonce" /> is the label's current, unexpired nonce. It issues nothing.</summary>
    /// <param name="label">The stream.</param>
    /// <param name="nonce">The nonce a proof carried.</param>
    /// <returns><see langword="true" /> when it is the current nonce.</returns>
    public bool IsCurrent(DpopNonceLabel label, string? nonce)
    {
        lock (_gate)
        {
            return _current.TryGetValue(label, out var held) && held.ExpiresAt > _time.GetUtcNow() && held.Value == nonce;
        }
    }

    /// <summary>Ends the label's current nonce at once; the next <see cref="Current" /> issues a new one.</summary>
    /// <param name="label">The stream.</param>
    public void Rotate(DpopNonceLabel label)
    {
        lock (_gate)
        {
            _current.Remove(label);
        }
    }

    /// <summary>Discards every current nonce and starts the random streams over, so a seeded test gets the same nonces again.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _current.Clear();
            _issuedCount = 0;
            _random.Restart();
        }
    }

    /// <summary>Copies what a snapshot keeps: the current nonces, how many were issued and each stream's position.</summary>
    /// <returns>The state, which later changes to the source do not change.</returns>
    public DpopNonceState Capture()
    {
        lock (_gate)
        {
            return new DpopNonceState(new Dictionary<DpopNonceLabel, (string Value, DateTimeOffset ExpiresAt)>(_current), _issuedCount, _random.Positions());
        }
    }

    /// <summary>Brings back what <see cref="Capture" /> copied.</summary>
    /// <param name="state">The captured state.</param>
    public void Restore(DpopNonceState state)
    {
        lock (_gate)
        {
            _current.Clear();

            foreach (var held in state.Current)
            {
                _current[held.Key] = held.Value;
            }

            _issuedCount = state.IssuedCount;
            _random.Restore(state.StreamPositions);
        }
    }
}
