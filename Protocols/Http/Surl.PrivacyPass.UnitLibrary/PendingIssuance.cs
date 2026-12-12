using System.Numerics;

namespace Surl.PrivacyPass;

/// <summary>A token request sent and its secrets kept: the client's state between RFC 9578 section 6.1 and 6.3.</summary>
public sealed class PendingIssuance
{
    internal PendingIssuance(TokenRequest request, byte[] tokenInput, BigInteger blindingInverse, TokenKey tokenKey)
    {
        Request = request;
        TokenInput = tokenInput;
        BlindingInverse = blindingInverse;
        TokenKey = tokenKey;
    }

    /// <summary>The request to send to the issuer.</summary>
    public TokenRequest Request { get; }

    internal byte[] TokenInput { get; }

    internal BigInteger BlindingInverse { get; }

    internal TokenKey TokenKey { get; }
}
