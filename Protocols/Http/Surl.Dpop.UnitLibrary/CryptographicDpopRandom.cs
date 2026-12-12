using System.Security.Cryptography;

namespace Surl.Dpop;

/// <summary>Unpredictable nonce bytes from the operating system's cryptographic generator; the default.</summary>
public sealed class CryptographicDpopRandom : IDpopRandom
{
    /// <inheritdoc />
    public void Fill(DpopNonceLabel label, Span<byte> destination)
    {
        RandomNumberGenerator.Fill(destination);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<DpopNonceLabel, long> Positions() => new Dictionary<DpopNonceLabel, long>();

    /// <inheritdoc />
    public void Restore(IReadOnlyDictionary<DpopNonceLabel, long> positions)
    {
    }

    /// <inheritdoc />
    public void Restart()
    {
    }
}
