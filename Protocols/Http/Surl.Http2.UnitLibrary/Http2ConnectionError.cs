namespace Surl.Http2;

/// <summary>
/// Why an HTTP/2 connection ends with <c>GOAWAY</c> (RFC 9113 section 5.4.1): the error code
/// sent and the reason the exchange log is given.
/// </summary>
/// <param name="Code">The <c>GOAWAY</c> error code.</param>
/// <param name="Reason">What the client did, for the log; never sent.</param>
/// <param name="IsLimit">
/// Whether the client passed a limit of ADR-0081 decision 5, so the close has a write deadline.
/// </param>
/// <param name="FrameAhead">
/// A frame still owed before a limit's <c>GOAWAY</c>, written within the same deadline.
/// </param>
internal sealed record Http2ConnectionError(Http2ErrorCode Code, string Reason, bool IsLimit = false, Http2Frame? FrameAhead = null);
