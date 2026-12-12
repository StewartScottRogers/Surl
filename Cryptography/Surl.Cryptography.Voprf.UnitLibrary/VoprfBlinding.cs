namespace Surl.Cryptography.Voprf;

/// <summary>What a client's <c>Blind</c> gives: the element to send and the scalar to finish with.</summary>
/// <param name="Blind">The blind scalar, 48 bytes; kept by the client for <c>Finalize</c>.</param>
/// <param name="BlindedElement">The blinded element, a 49-byte compressed point, sent to the server.</param>
public sealed record VoprfBlinding(byte[] Blind, byte[] BlindedElement);
