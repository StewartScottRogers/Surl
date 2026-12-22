namespace Surl.Protocol.Abstractions;

/// <summary>
/// The HTTP server judged a DPoP proof or a token presented with one, or issued a nonce (ADR-0223 decision 7; RFC 9449). It holds the
/// exchange, what was done, the request path, the public thumbprint of the proof's key and why when something was refused. It holds no
/// proof, token, nonce, <c>jti</c> or signature: a remembered <c>jti</c> is visible only as its SHA-256 through the <c>dpop</c> store's
/// <c>list_proofs</c>, and a nonce never.
/// </summary>
/// <param name="ExchangeId">The exchange of the request, when it has one.</param>
/// <param name="Action">What was done, in snake_case as the hosts write it: <see cref="ProofAccepted"/>, <see cref="ProofRefused"/>, <see cref="TokenRefused"/>, <see cref="NonceIssued"/> or <see cref="TokenBound"/>.</param>
/// <param name="Path">The request path, without its query.</param>
/// <param name="Thumbprint">The RFC 7638 thumbprint of the proof's key (a public key's hash), or empty when the proof was refused before it had a key.</param>
/// <param name="Reason">The refusal's name, or empty when nothing was refused.</param>
public sealed record DpopEvent(
    long? ExchangeId,
    string Action,
    string Path,
    string Thumbprint,
    string Reason) : SurlEvent
{
    /// <summary>The proof passed every check. The reason is empty.</summary>
    public const string ProofAccepted = "proof_accepted";

    /// <summary>The proof was refused. The reason is one of ADR-0223 decision 3's names, such as <c>jti-replayed</c> or <c>nonce-required</c>.</summary>
    public const string ProofRefused = "proof_refused";

    /// <summary>The proof was valid and its token was refused: <c>bearer-not-allowed</c>, <c>token-unknown</c>, <c>token-expired</c> or <c>token-key-mismatch</c>.</summary>
    public const string TokenRefused = "token_refused";

    /// <summary>The server sent a fresh nonce in a <c>DPoP-Nonce</c> field. The reason is empty.</summary>
    public const string NonceIssued = "nonce_issued";

    /// <summary>The provider bound a token to the proof's key. The reason is empty.</summary>
    public const string TokenBound = "token_bound";

    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Name(nameof(Action), Action);
        writer.Text(nameof(Path), Path);
        writer.Text(nameof(Thumbprint), Thumbprint);
        writer.Text(nameof(Reason), Reason);
    }
}
