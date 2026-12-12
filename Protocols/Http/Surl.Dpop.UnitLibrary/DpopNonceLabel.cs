namespace Surl.Dpop;

/// <summary>Which server a nonce stream belongs to; the two streams are different values (RFC 9449 section 9).</summary>
public enum DpopNonceLabel
{
    /// <summary>The authorization server's token endpoint, label <c>as</c>.</summary>
    AuthorizationServer,

    /// <summary>The resource server, label <c>rs</c>.</summary>
    ResourceServer,
}
