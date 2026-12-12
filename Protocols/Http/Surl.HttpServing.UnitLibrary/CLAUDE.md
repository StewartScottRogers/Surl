# Surl.HttpServing.UnitLibrary

Answering HTTP/1.1 requests on one connection, shared by the HTTP server and the extended servers
that answer HTTP/1.1 (S3, AzureStorage, GoogleCloudStorage, OciRegistry, McpServer, SignalR,
SocketIo, DnsQuery, Mqtt5), so none of them references `Surl.Protocol.Http` (ADR-0084, decision 1;
built by BL-407). Namespace `Surl.HttpServing`.

A server implements `IHttpRequestHandler` - decide an `HttpAnswer` for an `HttpRequest`, never
write it, never ask which HTTP version carried it (only a handler deciding an upgrade reads
`HttpRequest.Http1Version`, ADR-0091) - and its `ServeAsync` awaits
`new Http1ConnectionServer(handler, context).ServeAsync(connection)`.

Public, because a server uses them:

- `Http1ConnectionServer` - the loop: reads each head through `Surl.HttpMessage`'s
  `HttpConnectionReader` (head timeout, `--max-request-head`), refuses what RFC 9112 calls
  malformed (`505`, `431`, `408`, `400`, a missing or repeated `Host`, an invalid
  `Content-Length`) with `Date`, `Server: surl`, ADR-0186's text body (`HttpErrorText`: its
  `Content-Type` and `Content-Length`; a refused malformed `HEAD` gets those fields and no body
  byte, as does a head that could not be read after its request line named a `HEAD`; one whose
  request line was not read has no known method and keeps the text) and
  `Connection: close` before the handler sees it, answers the rest through the handler, and keeps or closes.
- `IHttpRequestHandler`, `HttpRequest`, `HttpAnswer`, `HttpAnswerBody` (none, bytes, a range
  of a content-store file - a `ContentFile` names the `ContentStore` it is copied from - or
  `Streamed`, produced after the head through an `HttpAnswerChunkWriter`: chunked over HTTP/1.1
  with `Transfer-Encoding: chunked` added by the writer, each non-empty piece one chunk, then
  `0\r\n\r\n` (RFC 9112 section 7.1); over HTTP/1.0 unframed, ended by closing the connection.
  Only `Http1AnswerWriter` writes one; the HTTP server's HTTP/2 and HTTP/3 writers never get one, BL-777),
  `IHttpRequestBody` (`DiscardAsync`, optionally hashing, and `CopyToAsync`, which keeps the
  body), `HttpRequestBodyDiscardOutcome`.
- `IHttpHeadNotReadRefuser` - a handler that also implements it words the refusal of a head that
  could not be read (`505`, `431`, `408`, `400`), given the outcome and the standard refusal; the
  answer it returns is written as a refusal with `Connection: close`, its body only when
  `HttpAnswerBody.Bytes` (BL-720; the S3 server's `400 RequestHeaderSectionTooLarge`). A handler
  that does not implement it gets the standard refusal, byte for byte as before.
- `HttpAnswer.DrainsBeforeClose` (default `true`) - whether a closing answer, refusal or not, is
  followed by the lingering drain (ADR-0024); `false` half-closes and returns, leaving what the
  client still sends unread and the close to the transport (BL-729; the S3 server's
  `EntityTooLarge` and `IncompleteBody`, ADR-0108 decision 7).
- `HttpAnswer.AsksForWriteDeadline` (default `false`) - the opt-in for an answer that is no
  refusal, such as a size refusal that keeps the connection open (BL-2196): its head, body and, when
  it closes the connection, half-close must be written within ADR-0006 section 5's one second on
  `ExchangeContext.TimeProvider`. Written in time, the bytes and keep-alive behaviour are those
  without it; past the deadline an exchange-log note says so and the connection is closed, never
  aborted, and not drained. A refusal has the deadline whatever this says; a takeover answer never
  has it. A `Streamed` body's producer must pass the token it is given to its chunk writer and its
  own waits, or the deadline cannot end them. In this library only `Http1AnswerWriter` reads it. The
  HTTP server's HTTP/2 writer reads it too, giving the deadline to an answer that asks, refusal or
  not, as its size limits' `413`s do (ADR-0006 amendment 7; BL-2206); nothing reads it over HTTP/3.
- `HttpAnswerBody.Streamed.EndWriteDueAt` (default: none) - asked once the producer has completed:
  the instant on `ExchangeContext.TimeProvider` by which the last chunk and, when the connection
  closes, the completion of writes must be written, for a producer that decides during the stream
  that the response's end has a deadline (the SignalR server's Server-Sent Events limit end,
  BL-2259). Written by then, the bytes and keep-alive behaviour are unchanged; otherwise (an instant
  already reached included, when none of the end is written) an exchange-log note says so and the
  connection is closed, never aborted, and not drained. It bounds that answer alone.
- `HttpAnswer.InterimResponses` (default none; BL-2816) - `HttpInterimResponse` (status and fields) heads written
  before the final one: by `Http1AnswerWriter` to HTTP/1.1 requests only, and as `HEADERS` without
  `END_STREAM` by the HTTP server's HTTP/2 and HTTP/3 writers. A refusal, takeover or dropped exchange writes none.
- `IHttpConnectionTakeover` - an `HttpAnswer.Takeover` is awaited after its `101` head is
  written, with the connection and its reader; nothing is drained or written after it.

Internal, visible to `Surl.HttpServing.UnitTests` only: `Http1RequestResponder`,
`Http1RequestBody` (`100 Continue` before the first read, ADR-0027), `HttpRequestBodyDiscarder`
(`Content-Length` and chunked, the upload limit, the chunk-line limit), `Http1AnswerWriter`
(status line, `Connection`, body, the one-second write deadline of a refusal or an answer that
asks for it, the end of a streamed answer by its instant, half-close),
`HttpConnectionPersistence` (RFC 9112 section 9.3), `HttpUnreadRequestDrainer` (the lingering
close, ADR-0024) and `ConnectionWriteStream`.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.HttpMessage.UnitLibrary`
and `Surl.Content.UnitLibrary`, and nothing else (`ProtocolIsolationTests.HorizontalLibraries`).
It never references a protocol server, and never constructs a `Socket`, `TcpListener`,
`UdpClient`, `SslStream` or `HttpListener`: it reads and writes only through the `IConnection`
it is handed, and times with `ExchangeContext.TimeProvider`.

The HTTP server's bytes are pinned by the recorded fixtures in `Surl.Protocol.Http.UnitTests`;
the bytes in `Surl.HttpServing.UnitTests` are written from RFC 9112 sections 6, 7 and 9 and
RFC 9110 section 10.1.1, through a handler that knows nothing of HTTP framing.
