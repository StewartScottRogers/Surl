using System.Security.Cryptography;

namespace Surl.ObliviousHttp;

/// <summary>The operating system's cryptographic random bytes: the default source, unpredictable and unseeded.</summary>
public sealed class CryptographicOhttpRandom : IOhttpRandom
{
    /// <inheritdoc />
    public void NextBytes(string label, Span<byte> destination) => RandomNumberGenerator.Fill(destination);
}
