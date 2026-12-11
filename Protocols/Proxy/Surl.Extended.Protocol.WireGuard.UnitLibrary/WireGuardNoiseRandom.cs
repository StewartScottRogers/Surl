using Surl.Cryptography.Noise;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>Gives the Noise responder its ephemeral private keys from the peer's <see cref="IWireGuardRandom"/>.</summary>
internal sealed class WireGuardNoiseRandom(IWireGuardRandom random) : INoiseRandom
{
    public void Fill(Span<byte> destination) => random.Fill(WireGuardRandomLabel.Ephemeral, destination);
}
