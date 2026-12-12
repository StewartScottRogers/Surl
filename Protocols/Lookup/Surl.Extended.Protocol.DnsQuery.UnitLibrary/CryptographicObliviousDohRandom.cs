using System.Security.Cryptography;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>Draws from the operating system's cryptographic random source; the kind does not matter.</summary>
public sealed class CryptographicObliviousDohRandom : IObliviousDohRandom
{
    /// <inheritdoc />
    public byte[] NextBytes(ObliviousDohRandomKind kind, int count) => RandomNumberGenerator.GetBytes(count);
}
