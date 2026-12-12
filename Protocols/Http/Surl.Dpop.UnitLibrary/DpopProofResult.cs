namespace Surl.Dpop;

/// <summary>What <see cref="DpopProofChecker.Check" /> decided.</summary>
/// <param name="Reason"><see cref="DpopProofReason.Valid" />, or the one reason the proof was refused.</param>
/// <param name="Thumbprint">The proof key's RFC 7638 thumbprint (base64url SHA-256), only when the proof is valid, so a token bound by <c>cnf.jkt</c> can be compared; <see langword="null" /> otherwise.</param>
public sealed record DpopProofResult(DpopProofReason Reason, string? Thumbprint)
{
    /// <summary>Whether the proof passed every check.</summary>
    public bool IsValid => Reason == DpopProofReason.Valid;
}
