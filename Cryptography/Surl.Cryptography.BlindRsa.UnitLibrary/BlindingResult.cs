using System.Numerics;

namespace Surl.Cryptography.BlindRsa;

/// <summary>What <see cref="BlindRsaClient.Blind(BlindRsaVariant, BlindRsaPublicKey, ReadOnlySpan{byte}, IRandomByteSource)" /> gives: the message to send and the secret to finish with.</summary>
/// <param name="BlindedMessage">The blinded message, <see cref="BlindRsaPublicKey.ModulusLength" /> bytes, sent to the signer.</param>
/// <param name="BlindingInverse">The inverse of the blinding factor, <c>inv</c> in RFC 9474, kept by the client for <see cref="BlindRsaClient.Finalize" />.</param>
public sealed record BlindingResult(byte[] BlindedMessage, BigInteger BlindingInverse);
