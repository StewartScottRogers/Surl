using System.Security.Cryptography;

namespace Surl.PrivacyPass;

/// <summary>Unpredictable bytes from the operating system's cryptographic generator; the default.</summary>
public sealed class CryptographicPrivacyPassRandom : IPrivacyPassRandom
{
    /// <inheritdoc />
    public void NextBytes(Span<byte> destination)
    {
        RandomNumberGenerator.Fill(destination);
    }
}
