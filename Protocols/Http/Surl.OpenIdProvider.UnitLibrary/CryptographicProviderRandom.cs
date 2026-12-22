using System.Security.Cryptography;

namespace Surl.OpenIdProvider;

/// <summary>
/// The provider's default source: the operating system's cryptographic random numbers.
/// </summary>
public sealed class CryptographicProviderRandom : IProviderRandom
{
    /// <inheritdoc />
    public byte[] NextBytes(ProviderRandomKind kind, int count) => RandomNumberGenerator.GetBytes(count);
}
