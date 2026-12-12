namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The random bytes Oblivious DoH needs (keys and response nonces), apart from <c>IIdentifierRandom</c> on purpose
/// (ADR-0124 decision 6, ADR-0222 decision 5): a cryptographic implementation by default, a seeded one for a test.
/// </summary>
public interface IObliviousDohRandom
{
    /// <summary>Draws <paramref name="count" /> bytes for <paramref name="kind" />.</summary>
    /// <param name="kind">What the bytes are for.</param>
    /// <param name="count">How many bytes.</param>
    /// <returns>The bytes.</returns>
    byte[] NextBytes(ObliviousDohRandomKind kind, int count);
}
