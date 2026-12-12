namespace Surl.Cryptography.Voprf;

/// <summary>
/// The source of the random bytes blinding scalars, proof scalars and generated keys draw: a
/// system source in production (<see cref="SystemRandomByteSource" />), a seeded one in a test
/// (<see cref="SeededRandomByteSource" />) so the same seed gives the same bytes every run.
/// </summary>
public interface IRandomByteSource
{
    /// <summary>Fills <paramref name="destination" /> with the next random bytes.</summary>
    /// <param name="destination">The span to fill completely.</param>
    void Fill(Span<byte> destination);
}
