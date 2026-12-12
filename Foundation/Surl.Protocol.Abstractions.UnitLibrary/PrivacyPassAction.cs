namespace Surl.Protocol.Abstractions;

/// <summary>What a Privacy Pass issuer or origin did, as a <see cref="PrivacyPassEvent"/> says (ADR-0224 decision 6 item 2).</summary>
public enum PrivacyPassAction
{
    /// <summary>An origin answered <c>401</c> with a <c>PrivateToken</c> challenge. The reason is empty.</summary>
    ChallengeSent,

    /// <summary>The issuer returned a <c>TokenResponse</c>. The reason is empty.</summary>
    TokenIssued,

    /// <summary>The issuer refused a token request: <c>unsupported-media-type</c>, <c>truncated-request</c>, <c>unsupported-type</c>, <c>unknown-key-id</c>, <c>out-of-range</c> or <c>too-large</c>.</summary>
    IssuanceRefused,

    /// <summary>The token was valid and unspent and the request went on to be served. The reason is empty.</summary>
    TokenAccepted,

    /// <summary>The token was refused: <c>malformed</c>, <c>wrong-type</c>, <c>unknown-key</c>, <c>wrong-challenge</c>, <c>bad-signature</c>, <c>already-spent</c> or <c>memory-full</c>.</summary>
    TokenRefused,
}
