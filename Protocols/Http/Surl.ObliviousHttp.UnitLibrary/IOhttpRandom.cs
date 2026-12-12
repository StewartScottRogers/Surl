namespace Surl.ObliviousHttp;

/// <summary>
/// The random bytes Oblivious HTTP draws: the gateway key and each response nonce. A label names the stream, so a seeded source
/// repeats each stream on its own (ADR-0215 decision 8).
/// </summary>
public interface IOhttpRandom
{
    /// <summary>The label of the gateway's X25519 private key.</summary>
    public const string KeyLabel = "key";

    /// <summary>The label of the nonce an encapsulated response starts with (RFC 9458 section 4.4).</summary>
    public const string ResponseNonceLabel = "response-nonce";

    /// <summary>Fills <paramref name="destination" /> with the next bytes of the stream named <paramref name="label" />.</summary>
    /// <param name="label">The stream; <see cref="KeyLabel" /> or <see cref="ResponseNonceLabel" />.</param>
    /// <param name="destination">Receives the bytes.</param>
    void NextBytes(string label, Span<byte> destination);
}
