namespace Surl.Dpop;

/// <summary>The randomness of DPoP nonces, one stream per label. Never <c>IIdentifierRandom</c> (ADR-0124 decision 6).</summary>
public interface IDpopRandom
{
    /// <summary>Fills <paramref name="destination" /> with the next bytes of the label's stream.</summary>
    /// <param name="label">The stream.</param>
    /// <param name="destination">The bytes to fill.</param>
    void Fill(DpopNonceLabel label, Span<byte> destination);

    /// <summary>Starts every stream over at its first value; a cryptographic source has nothing to start over.</summary>
    void Restart();
}
