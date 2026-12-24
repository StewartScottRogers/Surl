using Surl.HttpMessage;

namespace Surl.HttpServing;

/// <summary>
/// What an <see cref="IHttpRequestHandler"/> decided to answer a request with, before any HTTP
/// version's bytes are written for it (ADR-0081, decision 8; ADR-0084, decision 1).
/// </summary>
/// <param name="Status">The response status.</param>
/// <param name="Fields">
/// The response fields, in the order sent; the fields a version's framing owns, such as
/// HTTP/1.x's <c>Connection</c>, are left to that version's writer.
/// </param>
/// <param name="Body">The response body.</param>
/// <param name="IsRefusal">
/// Whether the request is refused: the client is told the server reads no more requests
/// after this one.
/// </param>
/// <param name="LeavesRequestBodyUnread">Whether the request's announced body was left unread.</param>
/// <param name="Takeover">
/// What owns the connection once the answer's head is written - an upgrade answered
/// <c>101 Switching Protocols</c> - or <see langword="null"/> when the connection stays HTTP's.
/// </param>
/// <param name="DrainsBeforeClose">
/// Whether, when the answer closes the connection, what the client still sends is read and
/// thrown away after the half-close (the lingering close, ADR-0024). <see langword="false"/>
/// leaves an unread request body unread and the close to the transport, as the S3 server's
/// <c>EntityTooLarge</c> and <c>IncompleteBody</c> close (ADR-0108, decision 7).
/// </param>
/// <param name="DropsExchange">
/// Whether a fault rule drops the exchange instead of answering (ADR-0141, amendment 1): nothing of
/// the answer is written. HTTP/1.x aborts the connection; HTTP/2 and HTTP/3 reset the request's
/// stream, since other streams share the connection. The rest of the answer is not used.
/// </param>
/// <param name="AsksForWriteDeadline">
/// Whether an answer that is no refusal must be written - head, body and, when it closes the
/// connection, the half-close - within one second on the exchange's clock (ADR-0006, section 5),
/// as a size refusal that keeps the connection open must. Written in time, it is sent as it would
/// be without this; past the deadline the connection is closed, never aborted. A refusal has the
/// deadline on HTTP/1.x whatever this says, and a <see cref="Takeover"/> answer never has it. The
/// HTTP server's HTTP/2 writer gives the deadline to an answer that asks, refusal or not, as its
/// size limits' refusals do (ADR-0006, amendment 7). HTTP/3 does not read it.
/// </param>
/// <param name="InterimResponses">
/// Interim (1xx) responses written, in order, before the final one (ADR-0221, decision 6;
/// BL-2816): <see langword="null"/> or empty writes none. HTTP/1.x writes each as a head with no
/// body and only to an HTTP/1.1 request (RFC 9110, section 15.2); HTTP/2 and HTTP/3 write each as
/// a <c>HEADERS</c> frame that does not end the stream. A refusal, a <see cref="Takeover"/> and a
/// dropped exchange write none.
/// </param>
/// <param name="HeadSource">
/// For the answer to a <c>HEAD</c> only (BL-2862): the file body the same request as a <c>GET</c> would have been
/// answered with, so a handler wrapping the answer can work out the head that <c>GET</c> would get (RFC 9110
/// section 9.3.2) without asking the content store, the login or the share rules again. Writers never send it;
/// <see langword="null"/>, the default, for every other answer.
/// </param>
public sealed record HttpAnswer(
    HttpStatus Status,
    IReadOnlyList<KeyValuePair<string, string>> Fields,
    HttpAnswerBody Body,
    bool IsRefusal,
    bool LeavesRequestBodyUnread,
    IHttpConnectionTakeover? Takeover = null,
    bool DrainsBeforeClose = true,
    bool DropsExchange = false,
    bool AsksForWriteDeadline = false,
    IReadOnlyList<HttpInterimResponse>? InterimResponses = null,
    HttpAnswerBody.ContentFile? HeadSource = null)
{
    /// <summary>
    /// The cut a fault rule makes in the body, or <see langword="null"/> when none does (ADR-0141, amendment 6). Every
    /// writer sends <see cref="Body"/> as <see cref="HttpAnswerBodyCut.Cutting"/> gives it; a refusal is never cut.
    /// </summary>
    public HttpAnswerBodyCut? BodyCut { get; init; }
}
