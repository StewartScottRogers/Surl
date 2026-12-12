using Surl.Cryptography.Voprf;

namespace Surl.PrivacyPass;

/// <summary>Lets an <see cref="IPrivacyPassRandom" /> feed <c>Surl.Cryptography.Voprf</c> (blinds, proof scalars, derived keys).</summary>
internal sealed class VoprfRandomByteSource(IPrivacyPassRandom random) : IRandomByteSource
{
    /// <inheritdoc />
    public void Fill(Span<byte> destination)
    {
        random.NextBytes(destination);
    }
}
