using Surl.Cryptography.Voprf;

namespace Surl.PrivacyPass;

/// <summary>The issuer's side of RFC 9578 section 5.2: checks a type 1 <c>TokenRequest</c> and answers it with an evaluated element and its DLEQ proof.</summary>
public sealed class VoprfTokenIssuer
{
    private readonly VoprfIssuerKey _key;

    private readonly VoprfP384Sha384 _suite;

    /// <summary>Makes an issuer for a key.</summary>
    /// <param name="key">The issuer's key.</param>
    /// <param name="random">Where the proof's random scalar comes from.</param>
    public VoprfTokenIssuer(VoprfIssuerKey key, IPrivacyPassRandom random)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(random);
        _key = key;
        _suite = new VoprfP384Sha384(new VoprfRandomByteSource(random));
    }

    /// <summary>The public token key the issuer advertises.</summary>
    public VoprfTokenKey TokenKey => _key.PublicKey;

    /// <summary>Checks a request and evaluates its blinded message.</summary>
    /// <param name="requestBytes">The body of the POST.</param>
    /// <param name="responseBytes">The 145-byte <c>TokenResponse</c> when accepted, otherwise empty.</param>
    /// <returns>The reason for a refusal, or <see cref="IssuanceFault.None" />.</returns>
    public IssuanceFault Issue(ReadOnlySpan<byte> requestBytes, out byte[] responseBytes)
    {
        responseBytes = [];
        var fault = VoprfTokenRequest.TryParse(requestBytes, out var request);
        if (fault != IssuanceFault.None)
        {
            return fault;
        }

        if (request!.TruncatedTokenKeyId != TokenKey.TruncatedKeyId)
        {
            return IssuanceFault.UnknownKeyId;
        }

        var evaluation = _suite.BlindEvaluate(_key.SecretKey, TokenKey.EncodedKey, [request.BlindedMessage.ToArray()]);
        if (!evaluation.IsSuccess)
        {
            return IssuanceFault.BlindedMessageOutOfRange;
        }

        responseBytes = [.. evaluation.Value.EvaluatedElements[0], .. evaluation.Value.Proof];

        return IssuanceFault.None;
    }
}
