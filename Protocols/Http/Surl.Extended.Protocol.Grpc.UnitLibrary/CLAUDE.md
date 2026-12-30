# Surl.Extended.Protocol.Grpc.UnitLibrary

An extended server (ADR-0083): it answers the `grpc` and `grpcs` schemes (served from `surl` by BL-445) the Curl port adds, which
upstream curl does not have. ADR-0116 decides how. A native gRPC call is HTTP/2 only; gRPC-Web is answered over HTTP/2 and over
HTTP/1.1 (ADR-0116 amendment 2). It is judged by its specifications - grpc/grpc's
PROTOCOL-HTTP2.md, PROTOCOL-WEB.md, statuscodes.md and compression.md, and the protobuf encoding guide - never by the Curl
port's output, and its unit tests replay bytes written by hand from those documents.

The first head clock (ADR-0006, Amendment 6; BL-2250): `GrpcProtocolServer` reads the HTTP/2 preface
within the time `ExchangeContext.GetFirstHeadTimeLeft()` gives when `ServeAsync` starts - the head
timeout less the time since `ExchangeContext.FirstHeadClockStartTimestamp`, or the whole head timeout
from then when that is null. When it runs out before the preface is complete the server notes it in the
exchange log and returns with nothing written (with no time left, whatever the client sent). A client
that sends something else or half-closes first still gets `GOAWAY` `PROTOCOL_ERROR`. An infinite head
timeout, or a time left longer than a timer can wait, starts no timer. The clock covers the preface
alone: each header block after it has its own head timeout in `Surl.Http2` (ADR-0081 decision 5). A
test clock used with the start timestamp moves `GetTimestamp` with its timers
(`ManuallyAdvancedTimeProvider` in the tests).

The calls on HTTP/2 (BL-443, ADR-0116 decisions 0 to 8), through `Surl.Http2`:

- `GrpcStreamHandler` is the `IHttp2StreamHandler` for one connection, built from the services served,
  the connection's `IHttpAuthenticationSession` and the `ExchangeContext` (clock, log, `--max-message`,
  `--max-filesize`). A wrong `:method` is HTTP `405` and a non-gRPC `content-type` HTTP `415`; then it
  judges, in decision 3's order, the subtype, `te: trailers`, authentication (only Basic and Bearer reach
  the session; `Challenge` is `UNAUTHENTICATED` with `www-authenticate` metadata, `Forbidden`
  `PERMISSION_DENIED`), `grpc-timeout`, `grpc-encoding` and the `:path`, and answers the first failure
  as Trailers-Only. It then serves the method within its deadline (`GrpcDeadline`, on the injected
  `TimeProvider`; `DEADLINE_EXCEEDED` when it passes). A client that resets or leaves gets nothing more,
  logged `CANCELLED`. A login is judged with the exchange's token, so resetting a stream never cuts a failed login's refusal delay short (BL-3124). A call still open when the exchange is cancelled (shutdown, `--idle-timeout`,
  `--max-time`) ends `UNAVAILABLE` `server shutting down` as Trailers or Trailers-Only, or `RST_STREAM`
  `CANCEL` when a reply was cut off mid-write (`GrpcResponseWriter.FinishAtShutdownAsync`), before the
  connection's `GOAWAY`, logged `ended UNAVAILABLE` (ADR-0116 amendment 1, BL-886).
  A size limit's `RESOURCE_EXHAUSTED` - a status whose `GrpcStatus.IsSizeLimitRefusal` is true: one of
  the very instances `MessageLargerThanTheLimit`, `CallLargerThanTheLimit` and
  `ReplyLargerThanTheLimit` - is written through
  `Http2RequestStream.TryWriteLimitRefusalAsync`: not written within one second on the exchange's clock,
  it is noted in the exchange log and the whole connection closes, never aborted (ADR-0006 amendment 7;
  BL-2262). A fault rule's or a request's own `RESOURCE_EXHAUSTED`, even with the same text, is a
  different status with no write deadline. A method reports a reply past the limit by awaiting its
  earlier `WriteReplyAsync` calls and then returning `ReplyLargerThanTheLimit`, so the second starts
  once they are written.
- `GrpcService` and `GrpcMethod` are what it serves: a method's `IsClientStreaming` decides whether the
  handler reads the whole request first and enforces exactly one message (`request cardinality
  violation`), and its `ServeAsync` answers through a `GrpcCall` and returns the status.
- `GrpcCall` is a call as its method sees it: `ReadRequestAsync` (decompressed, limit-checked, by
  `GrpcRequestReader`) and `WriteReplyAsync` (by `GrpcResponseWriter`, which writes Response-Headers
  before the first reply and ends with Trailers, or Trailers-Only when nothing was written).
- `EchoService` is the built-in `surl.test.Echo`: `Echo`, `Expand`, `Collect`, `Chat`, with `EchoRequest`'s
  `delay_milliseconds`, `status_code`/`status_message` and range checks (`INVALID_ARGUMENT`).
  `EchoService.File` is `surl/test/echo.proto` as a `ProtoFileDescriptor`.

gRPC-Web over HTTP/2 (BL-2758, ADR-0116 amendment 2 decisions 10 to 12; judged by grpc/grpc's PROTOCOL-WEB.md): a request whose
`content-type` is `application/grpc-web` or `application/grpc-web-text` (with `+proto` or no format; any other format is
`content-type not served`) is answered with no option, through the same `GrpcStreamHandler` path as a native call.
`GrpcWebProfile` reads the `content-type` and `accept` (reply text when `Accept` names `application/grpc-web-text`,
binary when it names only `application/grpc-web`, else the request's form) and gives the reply's `content-type`.
`te: trailers` is not required. `GrpcResponseWriter` then ends a call that wrote a reply with a trailers frame in the
body (`GrpcWebTrailersFrame`: `0x80`, 4-byte length, lower-case `grpc-status`/`grpc-message`/metadata lines ending CRLF)
and no HTTP/2 trailers; a call that wrote nothing stays Trailers-Only in the headers with an empty body. A text reply
base64-encodes each message and the trailers frame separately, one write each. `GrpcWebTextDecoder` decodes a text
request in 4-character groups as it arrives (padding anywhere; anything malformed is `request message did not parse`;
the encoded body is bounded at 4 * ceil(`--max-filesize` / 3) characters, `call larger than the limit`). A web call open at shutdown after its Response-Headers ends with its `UNAVAILABLE` trailers frame as one last `DATA` frame with `END_STREAM`, then the `GOAWAY` (BL-2877: `Http2RequestStream.TryWriteFarewellDataAsync`); `RST_STREAM` `CANCEL` when the windows cannot hold it.

gRPC-Web over HTTP/1.1 (BL-2759, ADR-0116 decision 13 and its BL-2759 implementation notes), read with `Surl.HttpMessage`:
`GrpcProtocolServer` still reads the HTTP/2 preface first (`grpcs` offers ALPN `h2` then `http/1.1`, BL-2871; a connection that agreed `h2` is never served HTTP/1.x); bytes that are not it but start with a method token go to
`GrpcHttp1Connection`, which reads each head with `HttpConnectionReader`, answers `405`/`415`/`400`/`431`/`408`/`505` with
`Connection: close`, reads the whole body (`GrpcHttp1RequestBody`: `Content-Length` or chunked, held to `--max-filesize`) and
serves the call through `GrpcStreamHandler.ServeCallAsync`, the same path as HTTP/2. `GrpcExchangeStream` is what the handler,
`GrpcRequestReader` and `GrpcResponseWriter` see of a call: `Http2GrpcExchangeStream` wraps an HTTP/2 stream and
`Http1GrpcExchangeStream` maps the writer's header block and `DATA` onto a status line, fields and chunks (the reply is
chunked, a Trailers-Only answer has `Content-Length: 0`). Keep-alive serves the next request until `Connection: close`, an
answer that leaves the body unread, or the end of the exchange. `GrpcConnectionBytesRedactor` picks the HTTP/2 or HTTP/1.x
redactor from the connection's first bytes.

Server reflection (BL-444, ADR-0116 decision 9):

- `ServerReflectionService` is built from the files served (`[EchoService.File]`) and adds its own
  two; its `Services` are `grpc.reflection.v1.ServerReflection` and `…v1alpha.ServerReflection`, each
  with the bidirectional `ServerReflectionInfo`, handed to `GrpcStreamHandler` beside the others. Each
  request read gets one response at once (`valid_host`, `original_request`, then
  `list_services_response`, `file_descriptor_response`, `all_extension_numbers_response` or
  `error_response` `NOT_FOUND` 5 `not found` / `INVALID_ARGUMENT` 3 `no request kind`); the stream
  ends OK at half-close. It keeps no state: each file is sent whole every time.
- `ProtoFileDescriptor`, `ProtoMessageDescriptor`, `ProtoFieldDescriptor`, `ProtoServiceDescriptor`,
  `ProtoMethodDescriptor` and `ProtoFieldType` describe a proto3 file that imports nothing, and write
  its `FileDescriptorProto` with `ProtobufWriter`, never `protoc`. `ServerReflectionFiles` holds the
  two `reflection.proto` files. A new service is described by its own `ProtoFileDescriptor` handed to
  `ServerReflectionService`; a file with imports would need `dependency` (3) and the closure added.

The framing, codec and statuses (BL-442, ADR-0116 decisions 1, 4, 5 and 6) need no HTTP/2:

- `LengthPrefixedMessage` is one Length-Prefixed-Message (Compressed-Flag, 4-byte big-endian length,
  message); `WriteUncompressed` frames a reply, always with Compressed-Flag 0.
- `LengthPrefixedMessageReader` reassembles a call's messages from reads split anywhere. It judges each
  message from its 5-byte prefix before reading it: a Compressed-Flag other than 0 and 1 is
  `request message did not parse` (`INTERNAL`), a length past `--max-message` is
  `message larger than the limit` and the call's lengths together past `--max-filesize`
  `call larger than the limit` (`RESOURCE_EXHAUSTED`). `Complete` refuses a body that ends inside a message.
- `GrpcMessageDecompression` reads `grpc-encoding` (`identity`, `gzip`, `deflate` in the zlib format,
  case-insensitive; anything else `UNIMPLEMENTED` `grpc-encoding not served`) and turns a message into its
  payload: Compressed-Flag 0 as is, 1 under identity `INTERNAL`, decompression stopping one byte past
  `--max-message`. `AcceptEncodingValue` is the `grpc-accept-encoding` every response carries.
- `GrpcTimeout.Read` reads the `grpc-timeout` fields: 1 to 8 ASCII digits and one unit `H M S m u n`;
  none is `null` (an infinite deadline), 0 is a deadline already passed, a nanosecond value rounds up to
  the 100 ns tick, and anything else, or two fields, is `INTERNAL` `malformed grpc-timeout`.
- `GrpcStatusCode` is statuscodes' 0 to 16. `GrpcStatus` is a code and its text; the library's fixed texts
  are its static members, `StatusValue` and `MessageValue` are the `grpc-status` and percent-encoded
  `grpc-message` header values (`GrpcStatusMessage.Encode`), and `FromException` maps any failure:
  a `GrpcCallException` to its own status, a `ProtobufFormatException` to `INTERNAL`
  `request message did not parse`, anything else to `UNKNOWN` `server error`.
- `ProtobufReader` and `ProtobufWriter` are the hand-written protobuf wire codec: varints (at most 10
  bytes), the `VARINT`, `I64`, `LEN` and `I32` wire types, groups read to their matching end (at most 100
  deep) only so they can be skipped, field numbers 1 to 2^29 - 1. `ProtobufField` is one field read, with
  typed accessors (`ReadInt32`, `ReadSInt64`, `ReadString`, `ReadMessage`, `ReadRepeatedVarints` for
  packed or unpacked, …) that refuse the wrong wire type, and its `Encoded` bytes so
  `ProtobufWriter.WriteEncodedField` keeps an unknown field. `ProtobufZigZag` is `sint32`/`sint64`.

Rules:

- No protobuf package and no `protoc`: the codec is hand-written (root `CLAUDE.md`, "Base class library only").
- Every failure that ends a call is a `GrpcCallException` carrying an ADR-0116 status, or a
  `ProtobufFormatException`; never invent a new `grpc-message` text outside `GrpcStatus` and ADR-0116.
- This library references `Surl.Protocol.Abstractions`, `Surl.Http2` and `Surl.HttpMessage`, never another protocol server.
- A new service plugs in as a `GrpcService` handed to `GrpcStreamHandler`; never add a switch on service
  names to the handler.

Faults (BL-1188, ADR-0124 decisions 4 and 9): `GrpcCallFaults` asks the exchange's fault plan once per call
that names a served method (`command` the method name, `path` the full `:path`). Delay holds the call (a reset of its stream ends the hold), drop
resets the stream with no response, an `error` rule with a reply of status 1 to 16 and an optional message
ends the call Trailers-Only with it. The point also names the logged-in account (`account`, from the
authentication verdict's `AccountName`; null when none), so a rule scoped with `account=` fires only for it (BL-1241).

Scripted methods (BL-2902, ADR-0116 amendment 3): `GrpcScriptedMethods` holds the unary methods a test scripted (`Add`: service, method, reply bytes or none, status 0 to 16, message, keep on reset; at most 1000, reply 1 MiB, message 1024 characters) and gives `GrpcStreamHandler` a `GrpcMethod` per call through `Find` (asked before the built-in services; `HasService` makes a missing method of a scripted service `unknown method`). A method with no reply and a failing status is Trailers-Only; with status 0 and no reply it replies one empty message. `GrpcProtocolServer` and `GrpcStreamHandler` take it as an optional last argument; the `grpc` store over it is `Surl.Composition.Stores`' `GrpcScriptedMethodStoreRegistration`. Tests: `GrpcScriptedMethodsTests`.
