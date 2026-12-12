using Surl.Dpop;

namespace Surl.Protocol.Http;

/// <summary>
/// What a DPoP-requiring HTTP server holds (ADR-0223): the proof checker over this instance's replay set and policy, the
/// resource server's nonce source when nonces are on, and the key thumbprints the configured tokens are bound to. With one,
/// a token is taken only as <c>Authorization: DPoP &lt;token&gt;</c> with a valid proof.
/// </summary>
public sealed class DpopRequirement
{
    private readonly DpopProofPolicy _policy;

    /// <summary>Makes the requirement.</summary>
    /// <param name="time">The clock proofs and nonces are judged against.</param>
    /// <param name="policy">The allowed algorithms and the <c>iat</c> window.</param>
    /// <param name="replaySet">This instance's remembered <c>jti</c> values.</param>
    /// <param name="nonces">The nonce source, or <see langword="null"/> when nonces are off.</param>
    /// <param name="boundThumbprints">The RFC 7638 thumbprints a proof's key must be one of; <see langword="null"/> or empty for any key.</param>
    public DpopRequirement(TimeProvider time, DpopProofPolicy policy, DpopReplaySet replaySet, DpopNonceSource? nonces = null, IEnumerable<string>? boundThumbprints = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(replaySet);
        _policy = policy;
        Nonces = nonces;
        BoundThumbprints = new HashSet<string>(boundThumbprints ?? [], StringComparer.Ordinal);
        ReplaySet = replaySet;
        Checker = new DpopProofChecker(time, policy, replaySet);
    }

    /// <summary>The name of the <c>dpop</c> store (ADR-0223 decision 7).</summary>
    public static Surl.Protocol.Abstractions.StoreName StoreName { get; } = new("dpop");

    /// <summary>What a proof may be signed with and how far its <c>iat</c> may be from the clock.</summary>
    public DpopProofPolicy Policy => _policy;

    /// <summary>This instance's remembered <c>jti</c> values, which a reset forgets (ADR-0223 decision 7).</summary>
    public DpopReplaySet ReplaySet { get; }

    /// <summary>The nonce source, or <see langword="null"/> when nonces are off.</summary>
    public DpopNonceSource? Nonces { get; }

    /// <summary>The thumbprints a configured token is bound to; empty when any key's valid proof is taken.</summary>
    public IReadOnlySet<string> BoundThumbprints { get; }

    /// <summary>The request field whose whole value the exchange log withholds, as it withholds <c>Authorization</c>: a proof is a credential for its method, URL and token until its <c>iat</c> window ends (ADR-0223 decision 9).</summary>
    internal static IReadOnlyList<string> WithheldFieldNames { get; } = ["DPoP"];

    internal DpopProofChecker Checker { get; }

    /// <summary>The <c>DPoP</c> challenge: <c>DPoP algs="..."</c>, with <c>error="..."</c> before <c>algs</c> when there is an error (RFC 9449 section 7.1).</summary>
    internal string Challenge(string? error) => error is null
        ? $"DPoP algs=\"{_policy.AlgsParameter}\""
        : $"DPoP error=\"{error}\", algs=\"{_policy.AlgsParameter}\"";
}
