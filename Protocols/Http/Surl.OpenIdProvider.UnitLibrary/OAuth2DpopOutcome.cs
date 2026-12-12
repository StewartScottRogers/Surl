namespace Surl.OpenIdProvider;

/// <summary>
/// What the token endpoint made of the <c>DPoP</c> header of a request.
/// </summary>
/// <param name="Thumbprint">The thumbprint of the proof's key, or <see langword="null"/> when there was no valid proof.</param>
/// <param name="Error">The error to answer, or <see langword="null"/> when the request has no proof or a valid one.</param>
/// <param name="Nonce">The nonce to send in <c>DPoP-Nonce</c> with <see cref="OAuth2Error.UseDpopNonce"/>.</param>
internal sealed record OAuth2DpopOutcome(string? Thumbprint, OAuth2Error? Error, string? Nonce)
{
    /// <summary>
    /// Gets the outcome of a request with no <c>DPoP</c> header, which gets an unbound Bearer token.
    /// </summary>
    public static OAuth2DpopOutcome NoProof { get; } = new(null, null, null);
}
