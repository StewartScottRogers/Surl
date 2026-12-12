using Surl.Jose;

namespace Surl.Dpop;

/// <summary>A proof read as far as its signature: why it was refused, or its verified key and payload.</summary>
internal sealed record DpopProofReading(DpopProofReason Reason, JsonWebKey? Key, byte[] Payload);
