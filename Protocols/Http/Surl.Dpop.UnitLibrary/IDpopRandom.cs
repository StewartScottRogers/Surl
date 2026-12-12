namespace Surl.Dpop;

/// <summary>The randomness of DPoP nonces, one stream per label. Never <c>IIdentifierRandom</c> (ADR-0124 decision 6).</summary>
public interface IDpopRandom
{
    /// <summary>Fills <paramref name="destination" /> with the next bytes of the label's stream.</summary>
    /// <param name="label">The stream.</param>
    /// <param name="destination">The bytes to fill.</param>
    void Fill(DpopNonceLabel label, Span<byte> destination);

    /// <summary>How many blocks of each label's stream have been drawn; empty for a source whose bytes are not repeatable.</summary>
    /// <returns>A copy of the positions, for a snapshot.</returns>
    IReadOnlyDictionary<DpopNonceLabel, long> Positions();

    /// <summary>Puts every stream back to the positions <see cref="Positions" /> returned, so the next nonces are the ones the snapshot's time would have drawn.</summary>
    /// <param name="positions">What <see cref="Positions" /> returned; a label it lacks starts at its first value.</param>
    void Restore(IReadOnlyDictionary<DpopNonceLabel, long> positions);

    /// <summary>Starts every stream over at its first value; a cryptographic source has nothing to start over.</summary>
    void Restart();
}
