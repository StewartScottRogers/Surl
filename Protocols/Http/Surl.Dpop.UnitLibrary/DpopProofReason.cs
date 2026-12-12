namespace Surl.Dpop;

/// <summary>Why <see cref="DpopProofChecker" /> accepted a DPoP proof, or the one reason it refused it (ADR-0223 decision 3).</summary>
public enum DpopProofReason
{
    /// <summary>The proof passed every check.</summary>
    Valid,

    /// <summary>The request had no <c>DPoP</c> field.</summary>
    ProofMissing,

    /// <summary>The request had more than one <c>DPoP</c> field (RFC 9449 section 4.3, check 1).</summary>
    ProofRepeated,

    /// <summary>The field value is not one well-formed JWS with a JSON header (check 2), or its header has a <c>crit</c> member.</summary>
    ProofMalformed,

    /// <summary>The field value is longer than 4096 characters.</summary>
    ProofTooLarge,

    /// <summary>The <c>typ</c> header is not <c>dpop+jwt</c> (check 4).</summary>
    WrongType,

    /// <summary>The <c>alg</c> header is <c>none</c>, symmetric, unknown, or not in the allowed list (check 5).</summary>
    AlgorithmNotAllowed,

    /// <summary>The header has no <c>jwk</c> member.</summary>
    JwkMissing,

    /// <summary>The <c>jwk</c> member is not a usable public key: not an object, an unknown kind, an EC key off P-256, a point off the curve.</summary>
    JwkMalformed,

    /// <summary>The <c>jwk</c> member holds a private key member (check 7).</summary>
    PrivateKey,

    /// <summary>The <c>jwk</c> member is an RSA key under 2048 bits.</summary>
    WeakKey,

    /// <summary>The <c>jwk</c> member is a kind of key the <c>alg</c> cannot use (an EC key with <c>RS256</c>, say).</summary>
    JwkWrongKind,

    /// <summary>The signature does not verify with the <c>jwk</c> key (check 6).</summary>
    BadSignature,

    /// <summary>A required claim (<c>jti</c>, <c>htm</c>, <c>htu</c>, <c>iat</c>) is absent (check 3).</summary>
    ClaimMissing,

    /// <summary>The payload is not a JSON object, or a claim has the wrong kind of value or length.</summary>
    ClaimMalformed,

    /// <summary>The <c>htm</c> claim differs from the request's method (check 8).</summary>
    MethodMismatch,

    /// <summary>The <c>htu</c> claim differs from the request's URI without query and fragment (check 9).</summary>
    UriMismatch,

    /// <summary>A nonce is demanded and the proof's <c>nonce</c> claim is absent or is not the current one (check 10).</summary>
    NonceRequired,

    /// <summary>The <c>iat</c> claim is older than the window (check 11).</summary>
    IatTooOld,

    /// <summary>The <c>iat</c> claim is further in the future than the window (check 11).</summary>
    IatInTheFuture,

    /// <summary>An access token was presented and the proof has no <c>ath</c> claim (check 12).</summary>
    AthMissing,

    /// <summary>The <c>ath</c> claim is not the access token's SHA-256 (check 12).</summary>
    AthMismatch,

    /// <summary>The <c>jti</c> was accepted before and is still remembered (RFC 9449 section 11.1).</summary>
    JtiReplayed,

    /// <summary>The replay set is full of live entries, so the proof is refused rather than evicting a remembered <c>jti</c>.</summary>
    ReplaySetFull,
}

/// <summary>The stable text name of a <see cref="DpopProofReason" />.</summary>
public static class DpopProofReasons
{
    /// <summary>The name an event or a test sees: the member name in lower-case words joined by hyphens.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>For example <c>jti-replayed</c> for <see cref="DpopProofReason.JtiReplayed" />.</returns>
    public static string NameOf(this DpopProofReason reason)
    {
        var words = new System.Text.StringBuilder();

        foreach (var character in reason.ToString())
        {
            if (char.IsUpper(character) && words.Length > 0)
            {
                words.Append('-');
            }

            words.Append(char.ToLowerInvariant(character));
        }

        return words.ToString();
    }
}
