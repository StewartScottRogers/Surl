namespace Surl.PrivacyPass;

/// <summary>A type 1 token request sent and its secrets kept: the client's state between RFC 9578 section 5.1 and 5.3.</summary>
public sealed class PendingVoprfIssuance
{
    internal PendingVoprfIssuance(VoprfTokenRequest request, byte[] tokenInput, byte[] blind, byte[] blindedElement, VoprfTokenKey tokenKey)
    {
        Request = request;
        TokenInput = tokenInput;
        Blind = blind;
        BlindedElement = blindedElement;
        TokenKey = tokenKey;
    }

    /// <summary>The request to send to the issuer.</summary>
    public VoprfTokenRequest Request { get; }

    internal byte[] TokenInput { get; }

    internal byte[] Blind { get; }

    internal byte[] BlindedElement { get; }

    internal VoprfTokenKey TokenKey { get; }
}
