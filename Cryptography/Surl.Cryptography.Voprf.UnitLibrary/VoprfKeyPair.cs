namespace Surl.Cryptography.Voprf;

/// <summary>A server's key pair.</summary>
/// <param name="SecretKey"><c>skS</c>, 48 bytes big-endian. Secret: keep it out of logs and events.</param>
/// <param name="PublicKey"><c>pkS</c>, a 49-byte compressed point.</param>
public sealed record VoprfKeyPair(byte[] SecretKey, byte[] PublicKey);
