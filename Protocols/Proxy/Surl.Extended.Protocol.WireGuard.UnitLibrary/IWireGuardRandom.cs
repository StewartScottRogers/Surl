namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// Where the peer draws its keys, session indexes and cookie secrets (ADR-0219 decision 8). It is not
/// <c>IIdentifierRandom</c>: that source is seeded by <c>--random-seed</c>, and a key must never be predictable by accident.
/// </summary>
public interface IWireGuardRandom
{
    /// <summary>Fills <paramref name="destination"/> with the next bytes of the stream named by <paramref name="label"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="label"/> is not a <see cref="WireGuardRandomLabel"/> member.</exception>
    void Fill(WireGuardRandomLabel label, Span<byte> destination);
}
