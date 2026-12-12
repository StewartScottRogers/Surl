namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// What a random value is for. A seeded <see cref="IWireGuardRandom"/> keeps one stream per label (ADR-0219 decision 8), so
/// drawing more of one kind never moves another.
/// </summary>
public enum WireGuardRandomLabel
{
    /// <summary>The peer's own static private key, when it is generated.</summary>
    Static = 0,

    /// <summary>An ephemeral private key of a handshake response.</summary>
    Ephemeral,

    /// <summary>A sender index, the number a client puts in a message to name a session.</summary>
    Index,

    /// <summary>A cookie secret or a cookie reply's nonce.</summary>
    Cookie,
}
