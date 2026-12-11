using System.Security.Cryptography;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>The default source: the operating system's cryptographic generator, different on every run.</summary>
public sealed class CryptographicWireGuardRandom : IWireGuardRandom
{
    /// <inheritdoc />
    public void Fill(WireGuardRandomLabel label, Span<byte> destination)
    {
        if (!Enum.IsDefined(label))
        {
            throw new ArgumentOutOfRangeException(nameof(label), label, "Not a WireGuard random label.");
        }

        RandomNumberGenerator.Fill(destination);
    }
}
