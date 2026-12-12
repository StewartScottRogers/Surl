namespace Surl.Dpop;

/// <summary>
/// What a <see cref="DpopNonceSource" /> holds at one moment, for a snapshot (ADR-0223 decision 7): the current nonces with their expiry,
/// the number of nonces issued and each random stream's position. A nonce is a value only the store's snapshot keeps; no event holds one.
/// </summary>
/// <param name="Current">Each label's current nonce and when it ends.</param>
/// <param name="IssuedCount">How many nonces were issued since the last reset.</param>
/// <param name="StreamPositions">How far each label's random stream has been drawn (empty for a cryptographic source).</param>
public sealed record DpopNonceState(
    IReadOnlyDictionary<DpopNonceLabel, (string Value, DateTimeOffset ExpiresAt)> Current,
    long IssuedCount,
    IReadOnlyDictionary<DpopNonceLabel, long> StreamPositions);
