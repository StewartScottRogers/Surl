namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// A client did something the session answers with <c>ERROR</c> and then a close (STOMP 1.2, "ERROR": the server "MUST close the
/// connection" after it).
/// </summary>
/// <param name="message">One of <see cref="StompErrors"/>' texts, the <c>ERROR</c>'s <c>message</c> header.</param>
/// <param name="detail">What the client did; the <c>ERROR</c>'s body.</param>
/// <param name="extraHeaders">Headers the <c>ERROR</c> carries beyond <c>message</c> and <c>receipt-id</c>, or <see langword="null"/>.</param>
internal sealed class StompViolationException(string message, string detail, IReadOnlyList<KeyValuePair<string, string>>? extraHeaders = null)
    : Exception(detail)
{
    /// <summary>What the client did, a fixed text written for the peer; the <c>ERROR</c>'s body.</summary>
    public string Detail { get; } = detail;

    /// <summary>The <c>ERROR</c>'s <c>message</c> header.</summary>
    public string ErrorMessage { get; } = message;

    /// <summary>The headers the <c>ERROR</c> carries beyond <c>message</c> and <c>receipt-id</c>.</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? ExtraHeaders { get; } = extraHeaders;
}
