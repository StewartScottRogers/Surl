# Surl.HttpMessage.UnitLibrary

Phase 4.

The HTTP/1.x message machinery the HTTP, WebSocket and RTSP servers share (ADR-0070), moved here
from `Surl.Protocol.Http.UnitLibrary` by BL-293 (ADR-0070 decision 2):

- `HttpMessageProtocol` - the protocol name and highest minor version a reader accepts and a
  response head writes: `Http11` (`HTTP`, 1) and `Rtsp10` (`RTSP`, 0).
- `HttpConnectionReader` - the request head read bounded by `ExchangeLimits.MaxRequestHeadBytes`,
  with the head timeout in `ReadNextRequestHeadAsync` (ADR-0070 decision 3). Its two-argument
  constructor reads `Http11`; the three-argument one reads the protocol it is given. The head
  clock (ADR-0006, Amendment 6): the first head (`isFirstHead`) has
  `ExchangeContext.GetFirstHeadTimeLeft()`, which counts the time since
  `FirstHeadClockStartTimestamp` (the whole head timeout when that is `null`); a later head has the
  whole `Limits.HeadTimeout` from its first byte, and the wait for that byte is not timed. The
  clock covers only `ReadNextRequestHeadAsync`'s head: not a body, and not `ReadRequestHeadAsync`,
  `WaitForBytesAsync` or `PeekByteAsync`, which take the caller's token.
- `HttpRequestHead`, `HttpRequestField`, `HttpRequestHeadReadResult`,
  `HttpRequestHeadReadOutcome`, `HttpStatus`, `HttpResponseHead` (with `AddChallengeFields`,
  one `WWW-Authenticate` field per value), `HttpRequestBodyFraming` and
  `HttpRequestBodyFramingKind` - public, because three servers use them. `HttpRequestHead` and
  `HttpResponseHead` default to `Http11` when no protocol is given.
- `HttpCommandFaults` - public: how the three servers ask `ExchangeContext.Faults` about a request at
  the `Command` stage (the `FaultPoint`, the listen URL as `ReportedListenUrl` formats it), read an
  HTTP or RTSP chosen-error reply (`TryReadChosenStatus`) or split any `<code> <text>` reply
  (`TrySplitCode`), and publish the `FaultAppliedEvent` (ADR-0134). `FindAndApplyAsync` applies a `Delay` itself (the request then goes on),
  returns an `Error` or `Drop` rule for the server to act on (ADR-0141 amendment 1), and notes any other kind as not applied.
- `HttpRequestHeadBytesRedactor` - public: the `IReceivedBytesRedactor` for HTTP/1.x and RTSP request
  heads (ADR-0182, BL-1421). It masks the credentials of `Authorization` and `Proxy-Authorization`
  (plus any extra field names it is given) as `****`, keeping the scheme word, passes a
  `Content-Length` body and a chunked body's sizes and data through unchanged and redacts the next
  head on the connection. A chunked body's trailer section is masked as a head's field lines are
  (ADR-0182 Amendment 32). Its head and trailer lines end at a line feed, with or without a CR, as
  the reader's do (Amendment 24). `HttpRequestHeadLineRule` is its internal line rule.
- `HttpRequestHeadLineReader`, `HttpRequestLineParser`, `HttpFieldLineParser` and `HttpSyntax` -
  internal, visible to `Surl.HttpMessage.UnitTests` only.

Which status answers which `HttpRequestHeadReadOutcome` (`400`, `431`, `408`, `505`) is each
server's, not this library's (ADR-0070 decision 4).

Namespace `Surl.HttpMessage`. This library references `Surl.Protocol.Abstractions.UnitLibrary`
and nothing else (ADR-0070 decision 1, amending ADR-0002's table); it never references
`Surl.Content`, `Surl.LineProtocol`, `Surl.Networking` or a protocol server. Protocol servers
may reference it; `Surl.Protocol.Http` does, and `Surl.Protocol.Ws` (BL-301) and
`Surl.Protocol.Rtsp` (BL-313) are to.

It reads and writes only through the `IConnection` the listener seam hands a server, with the
exchange's cancellation token, and times with `ExchangeContext.TimeProvider`. Never construct a
`Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`, and never touch the disk.

`Surl.HttpMessage.UnitTests` reads the request heads pinned upstream curl sent from
`Protocols/Http/Surl.Protocol.Http.UnitTests/Fixtures/`, embedded by link, so the bytes are recorded once.

`HttpRequestHeadBytesRedactor` takes an optional `claimsTarget` predicate (ADR-0182, amendment 38; BL-2787): a body of a request whose request-line target it claims is written as `****`, and it is an `ISentBytesRedactor` whose `RedactSent` gives the responses to `HttpResponseBodyWithholder` (internal), which frames each response and writes the body of one answering a claimed request as `****`. With no predicate every byte is written as given.
