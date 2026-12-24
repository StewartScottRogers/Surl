using Surl.Jose;

namespace Surl.Dpop;

/// <summary>What a server accepts in a proof: which signature algorithms, and how far <c>iat</c> may be from the clock.</summary>
public sealed class DpopProofPolicy
{
    /// <summary>The default <c>iat</c> window in seconds (ADR-0223 decision 2).</summary>
    public const int DefaultIatWindowSeconds = 300;

    /// <summary>The longest <c>iat</c> window in seconds.</summary>
    public const int MaximumIatWindowSeconds = 3600;

    private readonly HashSet<JwsAlgorithm> _allowed;

    /// <summary>Makes a policy.</summary>
    /// <param name="allowedAlgorithms">The algorithms accepted; <see langword="null" /> for RS256, PS256 and ES256.</param>
    /// <param name="iatWindowSeconds">How many seconds past or future <c>iat</c> may be, 1 to 3600.</param>
    /// <exception cref="ArgumentException">The algorithm list is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The window is outside 1 to 3600.</exception>
    public DpopProofPolicy(IReadOnlyCollection<JwsAlgorithm>? allowedAlgorithms = null, int iatWindowSeconds = DefaultIatWindowSeconds)
    {
        _allowed = [.. allowedAlgorithms ?? [JwsAlgorithm.Es256, JwsAlgorithm.Ps256, JwsAlgorithm.Rs256]];

        if (_allowed.Count == 0)
        {
            throw new ArgumentException("At least one algorithm must be allowed.", nameof(allowedAlgorithms));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(iatWindowSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iatWindowSeconds, MaximumIatWindowSeconds);
        IatWindow = TimeSpan.FromSeconds(iatWindowSeconds);
    }

    /// <summary>How far <c>iat</c> may be from the clock, past or future.</summary>
    public TimeSpan IatWindow { get; }

    /// <summary>The allowed algorithms' names, sorted ordinally.</summary>
    public IReadOnlyList<string> AlgorithmNames => [.. _allowed.Select(JwsAlgorithms.NameOf).Order(StringComparer.Ordinal)];

    /// <summary>The allowed names sorted ordinally and joined by single spaces: the <c>algs</c> parameter of a <c>DPoP</c> challenge (RFC 9449 section 7.1).</summary>
    public string AlgsParameter => string.Join(' ', AlgorithmNames);

    /// <summary>Whether a proof header's <c>alg</c> value is allowed; <c>none</c>, symmetric and unknown names never are.</summary>
    /// <param name="name">The <c>alg</c> value as the proof wrote it.</param>
    /// <returns><see langword="true" /> when the name is a supported algorithm on the allowed list.</returns>
    public bool Allows(string name)
    {
        return JwsAlgorithms.TryParse(name, out var algorithm) && _allowed.Contains(algorithm);
    }
}
