namespace Surl.Cryptography.Voprf;

/// <summary>What a server's <c>BlindEvaluate</c> gives: the evaluated elements and one proof for all of them.</summary>
/// <param name="EvaluatedElements">The evaluated elements, 49-byte compressed points, in the order of the blinded elements.</param>
/// <param name="Proof">The DLEQ proof, 96 bytes: the challenge scalar then the response scalar.</param>
public sealed record VoprfEvaluation(IReadOnlyList<byte[]> EvaluatedElements, byte[] Proof);
