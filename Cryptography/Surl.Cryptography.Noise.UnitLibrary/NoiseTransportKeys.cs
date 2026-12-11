namespace Surl.Cryptography.Noise;

/// <summary>The two transport keys a finished handshake yields, named for the side that holds them.</summary>
/// <param name="SendKey">The key this side encrypts with.</param>
/// <param name="ReceiveKey">The key this side decrypts with.</param>
public sealed record NoiseTransportKeys(byte[] SendKey, byte[] ReceiveKey);
