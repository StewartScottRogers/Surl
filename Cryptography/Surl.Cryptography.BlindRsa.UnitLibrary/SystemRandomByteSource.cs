using System.Security.Cryptography;

namespace Surl.Cryptography.BlindRsa;

/// <summary>The operating system's cryptographic random number generator as an <see cref="IRandomByteSource" />.</summary>
public sealed class SystemRandomByteSource : IRandomByteSource
{
    /// <inheritdoc />
    public void Fill(Span<byte> destination) => RandomNumberGenerator.Fill(destination);
}
