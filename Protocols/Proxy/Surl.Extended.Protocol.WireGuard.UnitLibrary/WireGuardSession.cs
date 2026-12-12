using Surl.Cryptography.Noise;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// What the peer keeps of an answered handshake: the index it gave (<see cref="LocalIndex"/>, which the client writes as the
/// receiver index of its data messages), the index the client gave, the client's public key and the transport keys.
/// It lives in memory only and is never published.
/// </summary>
/// <param name="LocalIndex">The sender index of the peer's response.</param>
/// <param name="RemoteIndex">The sender index of the client's initiation.</param>
/// <param name="PeerPublicKey">The client's static public key.</param>
/// <param name="TransportKeys">The keys derived by the handshake, named for this side.</param>
/// <param name="CreatedAt">The injected clock's time when the response was made.</param>
internal sealed record WireGuardSession(
    uint LocalIndex,
    uint RemoteIndex,
    byte[] PeerPublicKey,
    NoiseTransportKeys TransportKeys,
    DateTimeOffset CreatedAt);
