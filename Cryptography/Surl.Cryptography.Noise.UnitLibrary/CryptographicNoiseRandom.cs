using System.Security.Cryptography;

namespace Surl.Cryptography.Noise;

/// <summary>The operating system's cryptographic random number generator: what a real peer uses for ephemeral keys.</summary>
public sealed class CryptographicNoiseRandom : INoiseRandom
{
    /// <inheritdoc/>
    public void Fill(Span<byte> destination) => RandomNumberGenerator.Fill(destination);
}
