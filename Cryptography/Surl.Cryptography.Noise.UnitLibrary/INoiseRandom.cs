namespace Surl.Cryptography.Noise;

/// <summary>Where a handshake gets the ephemeral private key it generates; a test passes a fixed one.</summary>
public interface INoiseRandom
{
    /// <summary>Fills <paramref name="destination"/> with random bytes.</summary>
    void Fill(Span<byte> destination);
}
