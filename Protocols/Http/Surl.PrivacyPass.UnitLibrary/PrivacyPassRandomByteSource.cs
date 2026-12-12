using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass;

/// <summary>Lets an <see cref="IPrivacyPassRandom" /> feed <c>Surl.Cryptography.BlindRsa</c> (blinding, salts, seeded key generation).</summary>
public sealed class PrivacyPassRandomByteSource : IRandomByteSource
{
    private readonly IPrivacyPassRandom _random;

    /// <summary>Wraps a source.</summary>
    /// <param name="random">The source the bytes come from.</param>
    public PrivacyPassRandomByteSource(IPrivacyPassRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _random = random;
    }

    /// <inheritdoc />
    public void Fill(Span<byte> destination)
    {
        _random.NextBytes(destination);
    }
}
