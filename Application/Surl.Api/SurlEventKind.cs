using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// The kinds of event a <see cref="SurlServer"/> keeps for <see cref="SurlServer.FindEvents"/>, one per
/// <see cref="SurlEvent"/> record it keeps; exchange bytes are kept on <see cref="SurlServer.Exchanges"/>
/// instead, so they have no kind here (ADR-0124 decision 1, ADR-0143).
/// </summary>
public enum SurlEventKind
{
    /// <summary>An <see cref="ExchangeStartedEvent"/>: a listener accepted a client.</summary>
    ExchangeStarted,

    /// <summary>An <see cref="ExchangeEndedEvent"/>: an exchange's connection closed.</summary>
    ExchangeEnded,

    /// <summary>A <see cref="LoginJudgedEvent"/>: a login was accepted or refused.</summary>
    LoginJudged,

    /// <summary>A <see cref="StoreChangedEvent"/>: a store gained, changed or lost something.</summary>
    StoreChanged,

    /// <summary>A <see cref="FaultAppliedEvent"/>: a fault rule acted.</summary>
    FaultApplied,

    /// <summary>A <see cref="HookFailedEvent"/>: a hook threw or ran out of time.</summary>
    HookFailed,

    /// <summary>A <see cref="ConsumerGroupChangedEvent"/>: a consumer group's membership or generation changed.</summary>
    ConsumerGroupChanged,

    /// <summary>A <see cref="CookieReceivedEvent"/>: a client sent a cookie in a <c>Cookie</c> header.</summary>
    CookieReceived,

    /// <summary>A <see cref="TunnelSessionEvent"/>: a tunnel session was established, rekeyed or ended.</summary>
    TunnelSession,

    /// <summary>A <see cref="MasqueTunnelEvent"/>: a MASQUE tunnel was opened, refused or closed.</summary>
    MasqueTunnel,

    /// <summary>An <see cref="ObliviousDnsEvent"/>: an Oblivious DNS over HTTPS query was answered or refused.</summary>
    ObliviousDns,

    /// <summary>An <see cref="ObliviousRequestEvent"/>: an Oblivious HTTP gateway answered the request sealed inside an encapsulated request.</summary>
    ObliviousRequest,

    /// <summary>A <see cref="ClientHintRuleAppliedEvent"/>: a <c>--vary</c> rule chose the file a request was answered with, or none did.</summary>
    ClientHintRuleApplied,

    /// <summary>A <see cref="PeerRefusedEvent"/>: a listener closed a connection unanswered because its peer is not one it admits.</summary>
    PeerRefused,

    /// <summary>A <see cref="PrivacyPassEvent"/>: a Privacy Pass issuer or origin sent a challenge, issued, accepted or refused a token (ADR-0224).</summary>
    PrivacyPass,

    /// <summary>A <see cref="DpopEvent"/>: the HTTP server judged a DPoP proof or its token, or issued a nonce (ADR-0223).</summary>
    Dpop,

    /// <summary>A <see cref="WebSocketSubprotocolEvent"/>: a WebSocket upgrade chose a subprotocol, or a subprotocol session received or sent a message (ADR-0225).</summary>
    WebSocketSubprotocol,

    /// <summary>A <see cref="WebSocketOpenedEvent"/>: a WebSocket was opened, on HTTP/1.1, HTTP/2 or HTTP/3 (ADR-0227).</summary>
    WebSocketOpened,

    /// <summary>An <see cref="SshForwardedChannelEvent"/>: an SSH <c>direct-tcpip</c> channel was opened, closed or refused (ADR-0051 Amendment 3).</summary>
    SshForwardedChannel,
}
