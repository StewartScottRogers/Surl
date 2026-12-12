# ADR-0116 — How the gRPC server answers `grpc` and `grpcs`

- **Status:** Accepted
- **Date:** 2026-11-05
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-05,
  in BL-441. BL-442 builds the library with its message framing, protobuf codec, `grpc-timeout`
  parser, compression and status mapping (decisions 1, 4, 5 and 6), BL-443 answers calls on HTTP/2
  streams with validation, trailers, deadlines, authentication and limits (decisions 0 to 8),
  BL-444 answers server reflection (decision 9), BL-445 serves both schemes from `surl`
  (decision 0's listeners and ALPN), and BL-446 runs the Curl port's client against it.
- **Builds on:** [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md)
  (the oracle is the specification; the Curl port is never proof; ports 80 and 443),
  [ADR-0086](ADR-0086-how-the-extended-servers-share-http-2-http-3-and-quic.md) decisions 1 and 6
  (`Surl.Http2` and its `IHttp2StreamHandler`; `grpc` prior knowledge, `grpcs` ALPN `h2`; what a
  `grpcs` server does without ALPN is this ADR's), [ADR-0081](ADR-0081-how-surl-serves-http-2.md)
  decision 5 (the HTTP/2 `SETTINGS` and limits `Surl.Http2` keeps),
  [ADR-0032](ADR-0032-secure-by-default-authentication-accounts-and-self-signed.md) sections 1, 3, 6
  and 8 (accounts, plain-text logins, `IHttpAuthenticationSession`, the refusal delay),
  [ADR-0100](ADR-0100-the-stores-synergetic-protocols-share-files-mail-the-message-bus-and-accounts.md)
  decision 4 (one account set; a Bearer token is an empty-name account's password),
  [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) (limits and fixed error text) and
  [ADR-0010](ADR-0010-the-server-side-tls-contract.md) (TLS through the listener seam).
- **Amends:** nothing. Amendment 2 (2026-12-12, BL-2757) amends decisions 0, 3 and 4 for gRPC-Web.

## Context

`Surl.Extended.Protocol.Grpc` (in `Protocols/Http/`, ADR-0083's table) answers the `grpc` and
`grpcs` schemes the Curl port adds, on ports 80 and 443 (ADR-0083 decision 7). By ADR-0083
decision 1 it is judged by its specification, not by upstream curl, which has no gRPC, and not by
the Curl port. The specifications read (2026-11-05, grpc/grpc `master`; the documents carry no
version, so the date read is the pin) are:

- **"gRPC over HTTP2"** (`doc/PROTOCOL-HTTP2.md`; below "PROTOCOL-HTTP2"): "Requests" (the
  Request-Headers grammar: Call-Definition, `te`, `grpc-timeout`, `content-type`,
  `grpc-encoding`, `grpc-accept-encoding`, Custom-Metadata; Length-Prefixed-Message), "Responses"
  (Response-Headers, Trailers, Trailers-Only, `grpc-status`, `grpc-message` percent-encoded),
  "HTTP2 Transport Mapping" ("Errors", "Connection Management": GOAWAY and PING);
- **"Status codes and their use in gRPC"** (`doc/statuscodes.md`; below "statuscodes"): the
  codes 0 to 16 and the table of codes the library generates;
- **"HTTP to gRPC Status Code Mapping"** (`doc/http-grpc-status-mapping.md`): for clients that get
  no `grpc-status`; it says servers should not use it to choose HTTP statuses;
- **"gRPC Compression"** (`doc/compression.md`; below "compression"): `UNIMPLEMENTED` with
  `grpc-accept-encoding` for an encoding the server lacks, `INTERNAL` for a set Compressed-Flag
  without an encoding;
- **"gRPC Server Reflection Tutorial"/design** (`doc/server-reflection.md`; below "reflection")
  with `src/proto/grpc/reflection/v1/reflection.proto` (below "reflection.proto");
- **the protobuf encoding guide** (<https://protobuf.dev/programming-guides/encoding/>) and
  `descriptor.proto` (`FileDescriptorProto` and the descriptors it holds).

Where these leave the server a choice - which services exist, the HTTP answer to a request that is
not gRPC, the status for a missing `te`, the limits - this ADR decides, and says so.

The port's `Curl.Extended.Protocol.Grpc.UnitLibrary` and its matrices `Grpc.md`,
`Grpc-Responses.md`, `Grpc-Transport.md` and `Grpc-Reflection.md` were read only to learn what a
client sends, so the server accepts it: one HTTP/2 connection (prior knowledge on `grpc`, TLS with
ALPN `h2` on `grpcs`, refusing the connection when `h2` is not agreed); Request-Headers in the
order `:method POST`, `:scheme`, `:path /<Service>/<Method>`, `:authority`, `grpc-timeout` when
`-m` is given, `te: trailers`, `content-type: application/grpc`, `user-agent`, then `-H` values as
Custom-Metadata (so `authorization` arrives as metadata); one uncompressed request message; no
`grpc-accept-encoding`; and, without a `.proto` file, a reflection v1 stream on the same connection
asking `file_containing_symbol` for the service, then `file_by_filename` for each missing
dependency, before the call. Nothing below is taken from the port's output, and no expected byte
comes from it.

## Decision

### 0. What the server is

- **One gRPC server** on HTTP/2. `Surl.Extended.Protocol.Grpc` references
  `Surl.Protocol.Abstractions` and `Surl.Http2` (ADR-0086 decision 1; BL-443 adds the reference),
  never another protocol server. It is an `IHttp2StreamHandler`: `Surl.Http2` owns the preface,
  `SETTINGS`, flow control, `PING` (echoed exactly, PROTOCOL-HTTP2 "PING"), `GOAWAY` and the
  HTTP/2 limits of ADR-0081 decision 5; the gRPC server sees one request stream per call. Time
  comes from `ExchangeContext.TimeProvider`. Protobuf is hand-written (no package, root
  `CLAUDE.md`).
- **`grpc`** is HTTP/2 with prior knowledge: the client's first bytes must be the HTTP/2 preface,
  answered as `Surl.Http2` answers an invalid one (RFC 9113 section 3.4: `GOAWAY`
  `PROTOCOL_ERROR`, then close). No `Upgrade: h2c` and no HTTP/1.1: PROTOCOL-HTTP2 maps gRPC onto
  HTTP/2 only.
- **`grpcs`** is TLS from the first byte (`ImplicitTlsSchemeServer`, ADR-0010), TLS 1.2 and 1.3,
  `--cert` or `--self-signed` required (`CertificateProblem` (58) without), no client certificate,
  ALPN offering exactly `h2` (BL-445). A client that offers no ALPN is still served when its first
  bytes are the HTTP/2 preface: ALPN is how a client learns the server speaks HTTP/2, and one that
  sends the preface already assumes it. A client whose ALPN list lacks `h2` gets whatever the
  platform's TLS gives (RFC 7301 section 3.2's `no_application_protocol` alert where it sends one),
  and if the handshake completes, the preface check above.
- **Ports** 80 (`grpc`) and 443 (`grpcs`) when the listen URL names none (ADR-0083 decision 7).

### 1. The services served

- **One built-in test service, `surl.test.Echo`**, in the file `surl/test/echo.proto`, plus
  reflection (decision 9). Nothing else: no health service (`grpc.health.v1.Health` is
  `UNIMPLEMENTED` like any unknown service), no services from a user's `.proto` file. A
  `.proto` given on the command line would need a way to produce replies that no gRPC document
  defines (a reply language, or canned replies per method); the built-in service already lets a
  client exercise each call shape, each status and deadlines, with or without reflection. A later
  ADR may add user services; nothing here prevents it.
- **The file**, served by reflection byte for byte as the `FileDescriptorProto` this text
  describes (BL-444 builds it in code, never with `protoc`), and printed by `surl --aihelp grpc`
  (BL-445) so a client can call with a `.proto` file instead of reflection:

  ```proto
  syntax = "proto3";

  package surl.test;

  message EchoRequest {
    string message = 1;
    uint32 count = 2;
    int32 status_code = 3;
    string status_message = 4;
    uint32 delay_milliseconds = 5;
  }

  message EchoReply {
    string message = 1;
    uint32 index = 2;
  }

  service Echo {
    rpc Echo (EchoRequest) returns (EchoReply);
    rpc Expand (EchoRequest) returns (stream EchoReply);
    rpc Collect (stream EchoRequest) returns (EchoReply);
    rpc Chat (stream EchoRequest) returns (stream EchoReply);
  }
  ```

- **What each method does.** `delay_milliseconds` (at most 60000) waits on the `TimeProvider`
  before each reply, so a test can make a deadline pass. `status_code` 0 means OK; 1 to 16 ends the
  call with that status and `status_message` as its `grpc-message`, so a test can see any status a
  server sends. Each is the service's own answer, not the library's (statuscodes lets an
  application send any code).
  - `Echo` (unary): one reply, `message` copied, `index` 0; or, with a `status_code`, no reply and
    Trailers-Only with that status.
  - `Expand` (server streaming): `count` replies (0 to 1000), each with `message` copied and
    `index` 0, 1, 2, …, then trailers with `status_code` (so a status may follow messages).
  - `Collect` (client streaming): reads every request until the client half-closes, then one reply
    whose `message` is the requests' messages concatenated in order and whose `index` is how many
    requests came; a request with a `status_code` ends the call with it at once, no reply.
  - `Chat` (bidirectional): one reply per request as it arrives (`message` copied, `index` its
    position from 0), each after its delay; a request with a `status_code` ends the call with it at
    once; trailers OK when the client half-closes.
  - `count` above 1000, `status_code` outside 0 to 16, or `delay_milliseconds` above 60000 is
    `INVALID_ARGUMENT` (3), `grpc-message` `request field out of range`.

### 2. Unary and streaming

All four call shapes are served, and reflection is bidirectional streaming (decision 9). Reading
and writing run independently on the `Http2RequestStream` (ADR-0086 decision 1), so `Chat` and
reflection answer each request before the client half-closes. A unary or server-streaming method
that receives no request message, or more than one, before the client half-closes is
`UNIMPLEMENTED` (12), `grpc-message` `request cardinality violation` (statuscodes, "Request
cardinality violation"). A request message whose protobuf does not decode (a truncated varint or
length, a known field with the wrong wire type, a string that is not UTF-8) is `INTERNAL` (13),
`grpc-message` `request message did not parse` (statuscodes, "Error parsing request proto").
Unknown fields are skipped, as the encoding guide says. An exception the service did not expect is
`UNKNOWN` (2), `grpc-message` `server error`, and the verbose log names it.

### 3. Request validation (PROTOCOL-HTTP2 "Requests")

`Surl.Http2` has already refused a malformed HTTP/2 request (RFC 9113 sections 8.2 and 8.3,
`RST_STREAM` `PROTOCOL_ERROR`). The gRPC server then checks, in this order, and answers the first
failure:

| Check | Answer | Why |
| --- | --- | --- |
| `:method` is `POST` | HTTP `405`, `allow: POST`, no body, `END_STREAM`; no `grpc-status` | not a gRPC call; PROTOCOL-HTTP2 names no answer, and the status mapping document says servers should not pick HTTP statuses from it, so the HTTP answer for a wrong method is given (RFC 9110 section 15.5.6); a client maps 405 to `UNKNOWN` |
| `content-type` begins with `application/grpc` | HTTP `415`, no body, `END_STREAM`; no `grpc-status` | PROTOCOL-HTTP2 "Requests": servers SHOULD answer 415, so other HTTP/2 clients do not read a gRPC error's 200 as success |
| `content-type` is `application/grpc` or `application/grpc+proto` (parameters after `;` ignored) | Trailers-Only `UNIMPLEMENTED` (12), `grpc-message` `content-type not served` | `+json` and custom subtypes are gRPC calls in a codec the server lacks; a gRPC status tells the client so |
| `te` is `trailers` | Trailers-Only `INTERNAL` (13), `grpc-message` `te: trailers required` | the grammar makes `te` part of every Call-Definition, "used to detect incompatible proxies"; a request without it came through something that may drop trailers, and the answer, being Trailers-Only, still arrives |
| authentication (decision 7) | `UNAUTHENTICATED` (16) or `PERMISSION_DENIED` (7) | decision 7 |
| `grpc-timeout` parses (decision 5) | Trailers-Only `INTERNAL` (13), `grpc-message` `malformed grpc-timeout` | the header is unreadable; statuscodes' parse failures are `INTERNAL` |
| `grpc-encoding` is served (decision 6) | Trailers-Only `UNIMPLEMENTED` (12) with `grpc-accept-encoding` | compression |
| `:path` is `/<service>/<method>` naming a served service and method | Trailers-Only `UNIMPLEMENTED` (12), `grpc-message` `unknown service` or `unknown method` | statuscodes, "Method not found at server"; judged after authentication, so an unauthenticated client learns nothing about what is served |

`:scheme`, `:authority`, `user-agent`, `grpc-message-type` and Custom-Metadata (ASCII and `-bin`)
are accepted and never checked or echoed; the verbose log records the metadata names. Request
headers are bounded by `Surl.Http2`'s `MAX_HEADER_LIST_SIZE` (`--max-message`), not
PROTOCOL-HTTP2's suggested 8 KiB: the shared library has one bound for every server.

### 4. Responses, Trailers-Only and `grpc-message` (PROTOCOL-HTTP2 "Responses")

- **A call that replies with messages** sends Response-Headers `:status 200`, `content-type` (the
  request's, `application/grpc` or `application/grpc+proto`) and
  `grpc-accept-encoding: identity,deflate,gzip`; then each reply as a Length-Prefixed-Message,
  Compressed-Flag 0; then Trailers (a `HEADERS` frame with `END_STREAM`) with `grpc-status` and,
  when not 0, `grpc-message`. `grpc-status` is sent even for OK ("Status must be sent in Trailers
  even if the status code is OK").
- **A call that ends before any message is sent** - every error above, and `Echo` or `Collect` with
  a `status_code` - is Trailers-Only: one `HEADERS` frame with `END_STREAM` holding `:status 200`,
  `content-type`, `grpc-status`, `grpc-message` and `grpc-accept-encoding`. Response-Headers are
  never sent without a message following, so an error is Trailers-Only exactly when nothing was
  written.
- **After the trailers**, if the client's half of the stream is still open, `RST_STREAM`
  `NO_ERROR` (RFC 9113 section 8.1), so a client still sending stops. `CANCEL` is sent only when a
  reply message was cut off mid-write (decision 5's deadline, the shutdown below): PROTOCOL-HTTP2
  "Errors" keeps it for an incomplete byte sequence.
- **`grpc-message`** is UTF-8, percent-encoded: every byte outside `%x20-%x7E`, and `%` itself, as
  `%` and two upper-case hex digits (PROTOCOL-HTTP2 "Responses", Percent-Encoded). The library's own
  texts are the fixed ASCII strings this ADR names; only `Echo`'s `status_message` comes from the
  client, and it is the client's own text.
- **A client's `RST_STREAM`** ends the call at once; nothing more is written, and the log records
  it as `CANCELLED`. **A connection that fails** cancels its calls (PROTOCOL-HTTP2 "Connection
  Management").
- **Shutdown, `--idle-timeout` and `--max-time`** are `Surl.Http2`'s `GOAWAY` naming the last stream
  processed, `NO_ERROR` (PROTOCOL-HTTP2: servers should send `GOAWAY` before terminating); calls in
  flight finish within the shutdown grace (ADR-0059), and any still open then get trailers
  `UNAVAILABLE` (14), `grpc-message` `server shutting down` (statuscodes, "Server shutting down"),
  or `RST_STREAM` `CANCEL` if a reply was cut off.
- The server sends no `PING` of its own: PROTOCOL-HTTP2 allows but does not require keep-alive
  PINGs, and `--idle-timeout` already ends a silent connection.

### 5. Deadlines (`grpc-timeout`)

- **Parsing** (PROTOCOL-HTTP2 "Requests", TimeoutValue and TimeoutUnit): 1 to 8 ASCII digits then
  exactly one unit `H`, `M`, `S`, `m`, `u` or `n`, nothing else, no spaces. Anything else -
  9 digits, no unit, two units, a sign - is malformed (decision 3). The grammar says "positive"; a
  value of 0 is read as a deadline already passed, the lenient reading of a clear intent, and gets
  `DEADLINE_EXCEEDED` at once. More than one `grpc-timeout` field is malformed.
- **No `grpc-timeout`** is an infinite deadline ("a server should assume an infinite timeout"),
  bounded only by `--max-time`.
- **The deadline** runs on the injected `TimeProvider` from when the request headers are judged.
  When it passes before the call ends, the call ends `DEADLINE_EXCEEDED` (4), `grpc-message`
  `deadline exceeded`: Trailers-Only if nothing was written, otherwise trailers after the last
  whole message, then decision 4's `RST_STREAM`. A deadline passing during a delay ends the delay.
  The deadline covers reflection streams too.

### 6. Compression (`grpc-encoding`, `grpc-accept-encoding`; compression)

- **Request encodings served:** `identity`, `gzip` (`GZipStream`) and `deflate` (the zlib format,
  `ZLibStream`), all in the BCL; names compared case-insensitively.
- **Another `grpc-encoding`** is Trailers-Only `UNIMPLEMENTED` (12), `grpc-message`
  `grpc-encoding not served`, with `grpc-accept-encoding: identity,deflate,gzip` (compression,
  "Compression Method Asymmetry Between Peers": the server MUST fail it `UNIMPLEMENTED` and list
  what it accepts, which never names the refused encoding). Checked before any message is read.
- **A message with Compressed-Flag 1** when `grpc-encoding` is absent or `identity` is `INTERNAL`
  (13), `grpc-message` `compressed flag set without grpc-encoding` (compression, test cases). A
  message that does not decompress is `INTERNAL`, `grpc-message` `message did not decompress`
  (statuscodes). Compressed-Flag 0 under any encoding is read as is.
- **Replies are never compressed**: Compressed-Flag 0, no `grpc-encoding` on the response. The
  client's `grpc-accept-encoding` is read and not needed; compression lets a peer reply
  uncompressed, and every reply's `grpc-accept-encoding` advertises what the server reads
  ("it MUST include said encoding in the response's `grpc-accept-encoding` header").

### 7. Authentication (ADR-0032; ADR-0100 decision 4)

- **Secure by default.** Every call, reflection included, is judged before its service is looked
  up, through the connection's `IHttpAuthenticationSession` (`StartHttpConnection`, ADR-0032 section
  6) with `HttpAuthenticationRequest("POST", <:path>, IsWrite: true, <regular fields>)`. The
  `authorization` metadata carries `Basic <base64(name:password)>` (an account) or
  `Bearer <token>` (an empty-name account whose password is the token, ADR-0100 decision 4), as
  the HTTP servers read them.
- **Only Basic and Bearer.** gRPC has no `401` round trip to carry a Digest, NTLM or Negotiate
  challenge, and the connection-bound ones cannot ride HTTP/2 (ADR-0081). An `authorization` with
  another scheme is `UNAUTHENTICATED` without asking the session.
- **Verdicts:** `Proceed` serves the call as the account named (or anonymous). `Challenge` is
  Trailers-Only `UNAUTHENTICATED` (16), `grpc-message` `unauthenticated`, carrying the verdict's
  `WWW-Authenticate` values as `www-authenticate` metadata (statuscodes: incorrect auth metadata
  is `UNAUTHENTICATED`; the status mapping document pairs it with 401). `Forbidden` is Trailers-Only
  `PERMISSION_DENIED` (7), `grpc-message` `permission denied`. Neither text names the account or
  the cause, and each waits the session's refusal delay (ADR-0032 section 8).
- **Plain text.** On `grpc` the session refuses credentials unless `--allow-plaintext-auth` is
  given (ADR-0032 section 3); `grpcs` logs in by default.
- **`--allow-anonymous`** serves calls without `authorization` as the anonymous caller; a call that
  carries credentials is still judged, and a bad one is never served as anonymous.
- Authorization is all or nothing: the built-in service touches no store, so there is no
  per-method permission and `PERMISSION_DENIED` comes only from the session.

### 8. Limits (ADR-0006)

| Limit | How the server applies it | Answer when hit |
| --- | --- | --- |
| a message (`--max-message`, 1048576) | the Length-Prefixed-Message length, judged from the 5-byte prefix before the message is read; and the decompressed size, decompression stopping one byte past it | `RESOURCE_EXHAUSTED` (8), `grpc-message` `message larger than the limit` (statuscodes, "larger than configured limit") |
| a call's request messages together (`--max-filesize`, 104857600) | the sum of their lengths on the wire | `RESOURCE_EXHAUSTED`, `grpc-message` `call larger than the limit` |
| a reply (`--max-message`) | `Collect`'s concatenation | `RESOURCE_EXHAUSTED`, `grpc-message` `reply larger than the limit` |
| concurrent calls | `Surl.Http2`'s `MAX_CONCURRENT_STREAMS` 100 a connection (ADR-0081 decision 5) | `RST_STREAM` `REFUSED_STREAM`, which a client maps to `UNAVAILABLE` (PROTOCOL-HTTP2 "Errors") |
| request headers, frames, flow control, head timeout | `Surl.Http2` (ADR-0081 decision 5) | its `GOAWAY` or `RST_STREAM` |
| `--max-connections`, `--max-connections-per-address` | `Surl.Http2`'s refusal (ADR-0081 decision 5) | `:status 503`, which a client maps to `UNAVAILABLE` |
| `--idle-timeout` (120 s), `--max-time` (3600 s) | `Surl.Http2` | `GOAWAY` `NO_ERROR`, decision 4 |
| `Expand`'s `count`, `delay_milliseconds` | 1000 replies, 60000 ms | `INVALID_ARGUMENT` (decision 1) |

No new option is added: ADR-0006's options cover what a test harness tunes.

### 9. Server reflection (reflection; reflection.proto)

- **Both versions.** `grpc.reflection.v1.ServerReflection/ServerReflectionInfo` and
  `grpc.reflection.v1alpha.ServerReflection/ServerReflectionInfo` are answered alike: the two
  `.proto` files declare the same messages and field numbers in different packages, and clients
  older than v1 ask v1alpha only. Each is described by its own file,
  `grpc/reflection/v1/reflection.proto` and `grpc/reflection/v1alpha/reflection.proto`.
- **One response per request**, in order, on the bidirectional stream, each written as soon as its
  request is read ("Any given request must either result in an error code or an answer"). Each
  response carries `valid_host` (the request's `host`) and `original_request` (the request as
  received). An `error_response` does not end the stream; the stream ends with trailers OK when
  the client half-closes.
- **`list_services`**: `list_services_response` naming `grpc.reflection.v1.ServerReflection`,
  `grpc.reflection.v1alpha.ServerReflection` and `surl.test.Echo`, in ordinal order.
- **`file_by_filename`**: the named file and its transitive dependencies ("all transitive
  dependencies of the returned file"), the requested file first. The three files import nothing,
  so each answer is one file.
- **`file_containing_symbol`**: the file declaring the fully qualified symbol, with its transitive
  dependencies. Symbols are packages' services (`surl.test.Echo`), methods (`surl.test.Echo.Echo`)
  and messages (`surl.test.EchoRequest`, `grpc.reflection.v1.ServerReflectionRequest`, …), and
  fields (`surl.test.EchoRequest.message`); a leading `.` is accepted.
- **No tracking of files sent.** reflection lets a server skip files already sent on the stream; the
  server always sends the whole closure, which is never wrong and keeps the stream stateless.
- **Extensions.** No file declares an extension: `file_containing_extension` is `error_response`
  `NOT_FOUND`; `all_extension_numbers_of_type` for a known message type is an
  `all_extension_numbers_response` with its `base_type_name` and no numbers, and for an unknown one
  `NOT_FOUND`.
- **Errors.** An unknown file name or symbol is `error_response` with `error_code` 5 (`NOT_FOUND`,
  reflection.proto's "Notably includes error code 5") and `error_message` `not found`; a request
  with no `message_request` set is `error_code` 3 (`INVALID_ARGUMENT`), `error_message`
  `no request kind`. These are the reflection service's answers, not library statuses, so
  statuscodes' "never generated by the library" does not apply.
- **Descriptors** are `FileDescriptorProto`s built in code with BL-442's codec: `name`, `package`,
  `message_type` (`DescriptorProto` with each `FieldDescriptorProto`'s `name`, `number`, `label`,
  `type`, `type_name` for messages, `json_name`), `service` (`ServiceDescriptorProto` with each
  `MethodDescriptorProto`'s `name`, `input_type`, `output_type`, and `client_streaming` and
  `server_streaming` each written only when true) and `syntax` `proto3`; reflection.proto's
  `oneof message_request` and `oneof message_response` as `oneof_decl` with each member's
  `oneof_index`. A field's `label` is `LABEL_REPEATED` for a `repeated` field (reflection.proto's
  `file_descriptor_proto`, `extension_number` and `service`) and `LABEL_OPTIONAL` for every other
  (`ProtoFieldDescriptor.IsRepeated`). A `ServerReflectionResponse` carries `valid_host` only when
  the request named a `host`.
- Reflection calls are judged by decisions 3, 5, 6, 7 and 8 like any call.

## Alternatives considered

- **Serve methods from a user's `.proto` file.** Rejected for now: replies would need a reply
  language no gRPC document defines, and a hand-written `.proto` parser; the built-in service
  covers each call shape and each status a client must handle. A later ADR may add it.
- **Accept a request without `te: trailers`.** Rejected: the grammar requires it, and refusing it
  with a status the client still receives tells it plainly that trailers may be lost on its path.
- **Answer a wrong `:method` with a gRPC status.** Rejected: such a request is not a gRPC call, and
  PROTOCOL-HTTP2 already answers the other non-gRPC case (wrong `content-type`) in HTTP.
- **Compress replies when the client accepts it.** Rejected: compression lets a server reply
  uncompressed, and one reply form is simpler to test; reading compressed requests is what a client
  needs.
- **Reflection v1 only.** Rejected: v1alpha costs a second descriptor and keeps older clients
  working.
- **PROTOCOL-HTTP2's suggested 8 KiB header bound.** Rejected: `Surl.Http2` has one
  `MAX_HEADER_LIST_SIZE` for every server, ADR-0081's `--max-message`.

## Consequences

- `surl grpc://127.0.0.1:0/` (with `--allow-anonymous`, or an account) is a gRPC server with the
  `surl.test.Echo` service in all four call shapes, deadlines, gzip and deflate requests, Basic and
  Bearer logins, and reflection v1 and v1alpha; `grpcs` adds TLS with ALPN `h2`.
- BL-442 to BL-444 build it, BL-445 serves it from `surl` (and puts the `.proto` text in
  `surl --aihelp grpc`), and the Curl port's client may connect to it as a live client in
  `Integration` tests (BL-446, ADR-0083).
- The requirement matrix [`Grpc.md`](../../Conformance/Extended/Grpc.md) traces each server-side
  requirement to BL-442, BL-443 or BL-444; each task replaces its ID with the named test.

## Amendment 1 - how a call open at shutdown is ended (BL-886, 2026-11-11)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-11.

Decision 4's shutdown bullet needs `Surl.Http2` to let a handler write once more after the
exchange is cancelled, because the exchange's cancellation (shutdown, `--idle-timeout`,
`--max-time`; ADR-0059) cuts every stream write off. The seam:

- **No change to `IHttp2StreamHandler` or `ExchangeContext`**, so `Surl.Protocol.Http`, the HTTPS
  proxy and DNS over HTTPS behave exactly as before; a handler that does nothing new is cut off
  as it always was.
- **`Http2RequestStream.IsExchangeCancelled`** says the connection's token is cancelled, which
  tells a handler's `OperationCanceledException` from the exchange apart from the client's
  `RST_STREAM` or close (which leave it false).
- **`Http2RequestStream.WriteFarewellTrailersAsync(fields)`** (a header block with `END_STREAM`)
  and **`WriteFarewellResetAsync(code)`** (`RST_STREAM`) are each written on a deadline token of
  their own, `Http2ConnectionServer.FarewellWriteDeadline` on the exchange's `TimeProvider` - the
  same bound as the connection's farewell `GOAWAY` (ADR-0059 decision 3). `ServeAsync` already
  awaits every handler before that `GOAWAY`, so a handler's farewell lands first.
- **gRPC** catches the cancellation `when (stream.IsExchangeCancelled)` before its client-`CANCELLED`
  catch and ends the call with `GrpcStatus.ServerShuttingDown` (`UNAVAILABLE`, `server shutting
  down`) as Trailers, or Trailers-Only when nothing was sent, or `RST_STREAM` `CANCEL` when a reply
  was cut off mid-write (`GrpcResponseWriter.IsWritingReply`). The log says `ended UNAVAILABLE`.

Rejected: a separate `ExchangeContext.ShutdownToken`-driven signal to every handler before the
writes are cut off. It would change when `Surl.Protocol.Http` and DNS over HTTPS stop writing,
and `--idle-timeout` and `--max-time` would need their own grace; ending the call after the
cut-off, on its own short deadline, needs neither.

## Amendment 1, 2026-11-19 (BL-1397)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions").

Decision 7 now names `IsWrite: true`: every call is judged as a write, so a server with no account refuses a caller without a login unless `--allow-anonymous` is given. `IsWrite: false` let `HttpAuthenticationSession` proceed anonymously when no account exists, which is ADR-0032 section 4's rule for an HTTP read. gRPC calls are not reads, and ADR-0032 Context items 1 and 2 keep anonymous access to HTTP, Gopher and TFTP only. Code: commit d4d69ab71 (BL-1397).

## Amendment 2: how the server answers gRPC-Web (BL-2757, 2026-12-12)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12.

**Amends:** decision 0 (`grpc` is HTTP/2 only, ALPN offers only `h2`), decision 3's table (the
`content-type`, `te` and `:method` rows) and decision 4 (how a call's end is written). Everything
not named here holds, native `application/grpc` calls included, byte for byte.

**Oracle.** The specification (ADR-0083 decision 1), `doc/PROTOCOL-WEB.md` in grpc/grpc ("gRPC Web";
below "PROTOCOL-WEB"), downloaded verbatim from `master` on 2026-12-12 (the document carries no
version, so the date read is the pin). Upstream curl has no gRPC-Web and no `--grpc-web` (curl 8.21.0
`--help all`, read 2026-12-11, BL-2757); it matters only as a client of this server over HTTP/1.1,
as `curl -H "content-type: application/grpc-web+proto" --data-binary @frame` posting the frame by
hand. Every byte the amendment's implementation pins that curl sends (the request line, `Content-Length`,
`Expect: 100-continue` above curl's threshold in `lib/http.c`) is measured with
`Record-CurlExchange.ps1` first, not taken from this text. The Curl port's `--grpc-web` client may
connect in an `Integration` test (BL-2762) and is never proof.

### 10. Content types answered (PROTOCOL-WEB "Content-Type")

- **Served:** `application/grpc-web`, `application/grpc-web+proto`, `application/grpc-web-text` and
  `application/grpc-web-text+proto`, compared case-insensitively, parameters after `;` ignored. A
  missing format is `+proto` ("the receiver should assume the default is `+proto`").
- **Not served:** a `+json`, `+thrift` or other format under either type is decision 3's
  `UNIMPLEMENTED` `content-type not served`, as a native `application/grpc+json` is: the bytes are
  gRPC-Web, the codec is not the server's.
- **The reply's `content-type`** is `application/grpc-web` or `application/grpc-web-text` (text
  when decision 12 says so), with `+proto` added exactly when the request named it. An error from
  decision 3 is Trailers-Only and carries the same `content-type`.
- **No option.** gRPC-Web is answered whenever the request's `content-type` asks for it. Nothing
  widens what a peer may do (it calls the same four methods through the same authentication,
  limits and deadlines), so there is nothing to turn on or to warn about, and the configuration
  model gains no field (ADR-0124's "it only grows", satisfied by growing by nothing).

### 11. Frames and the trailers block (PROTOCOL-WEB "Message framing")

- **Messages** are decision 4's Length-Prefixed-Messages, unchanged (Compressed-Flag 0, a 4-byte
  big-endian length, the message), and decisions 5, 6 and 8 read requests as they do for a native call.
- **The trailers frame** ends every call that wrote at least one message and every call that
  fails after writing one: byte `0x80` (the MSB set, "an uncompressed trailer"; `0x81`, the compressed
  one, is never sent), a 4-byte big-endian length, then the block. The block is the HTTP/1 header
  lines of PROTOCOL-WEB ("encoded as a HTTP/1 headers block (without the terminating newline), per
  RFC 7230 section 3.2"), each line `name: value` ended by `\r\n`, names lower-case, in this order:
  `grpc-status: <code>\r\n`, then, when the status is not 0 and has a text, `grpc-message: <the
  percent-encoded text>\r\n` (decision 4's encoding). OK is therefore the 5-byte prefix `80 00 00 00 10` and the 16 bytes of `grpc-status: 0\r\n`, 21 in all.
  Metadata a native call sends as trailers (`www-authenticate`, decision 7) goes in the block after
  `grpc-message`, lower-case, in the order the verdict gave it. The trailers frame is the last bytes
  of the body (PROTOCOL-WEB: "must be the last message of the response").
- **Trailers-Only** is unchanged from the gRPC protocol, as PROTOCOL-WEB says ("no change to the
  gRPC protocol spec"): one set of response headers, `200`, `content-type`, `grpc-status`,
  `grpc-message` and `grpc-accept-encoding`, and an empty body, over HTTP/2 with `END_STREAM` on the
  `HEADERS` frame and over HTTP/1.1 with `Content-Length: 0`. No trailers frame is written, because no
  message came first. Every error decision 3 lists is therefore the same answer as a native call's
  Trailers-Only, with the gRPC-Web `content-type`.
- **No HTTP trailers.** Over HTTP/2 the response is `HEADERS` (`:status 200`, `content-type`,
  `grpc-accept-encoding`), `DATA` with the frames, and `END_STREAM` on the last `DATA` (or an empty
  one). PROTOCOL-WEB: "decouple from HTTP/2 framing", "use EOF (end of body) to close the stream".
- **`te: trailers` is not required** for gRPC-Web (decision 3's `te` row is skipped): a browser cannot
  send `te`, and the trailers are in the body, so a proxy dropping HTTP trailers loses nothing.
  `x-user-agent`, `x-grpc-web` and the other headers a gRPC-Web client sends are metadata, accepted
  and never echoed (PROTOCOL-WEB "User Agent").
- **After the trailers frame** over HTTP/2, decision 4's `RST_STREAM` `NO_ERROR` applies; a reply cut
  off mid-write at shutdown is `RST_STREAM` `CANCEL` as before. Over HTTP/1.1 the body just ends (decision 13).

### 12. `grpc-web-text` is in, both ways (PROTOCOL-WEB "Text-encoded (response) streams")

- **Request.** A `content-type` of `application/grpc-web-text` has a base64 body (RFC 4648 section 4,
  standard alphabet). It is decoded as the stream arrives, in 4-character groups; padding (`=`) may end
  a group anywhere ("the implementation may send base64-encoded chunks with potential padding"), and
  decoding goes on after it. A byte outside the alphabet, padding followed by a partial group at the
  end, or a body that does not decode to whole Length-Prefixed-Messages is `INTERNAL`, `grpc-message`
  `request message did not parse`, as an unreadable protobuf message is (decision 2). The limits of
  decision 8 count the decoded bytes, and the encoded body is also bounded at 4/3 of `--max-filesize`
  rounded up, so base64 is not a way past them.
- **Response.** The reply is text when the request's `Accept` names `application/grpc-web-text`
  (any `+format`), binary when `Accept` names `application/grpc-web` and not the text type, and
  otherwise follows the request's `content-type`. A text reply base64-encodes each Length-Prefixed-Message
  and the trailers frame separately, padding included, and writes each as one flush ("the server
  runtime will always base64-encode and flush gRPC messages atomically"), so a client decoding group by
  group gets each message the moment it is written. Trailers-Only has an empty body in both forms.
  `Content-Transfer-Encoding` is never sent (PROTOCOL-WEB says it must not be).

### 13. HTTP/1.1, read with `Surl.HttpMessage`

- **One listener serves both.** `grpc` and `grpcs` already tell the connection's first bytes by
  `Http2ConnectionPreface` (ADR-0081 decision 3, which exists to tell the preface from an HTTP/1.x head).
  The preface is HTTP/2 as before. A first line that is a request line (`<method> <target> HTTP/1.x`,
  `HttpRequestLineParser`) is HTTP/1.1, and only gRPC-Web is answered on it. Anything else is
  decision 0's `GOAWAY` `PROTOCOL_ERROR`. PROTOCOL-HTTP2 still maps native gRPC onto HTTP/2 only, so
  an HTTP/1.1 request whose `content-type` is not gRPC-Web is answered, in order: `405` with `allow: POST`
  (the method is not `POST`), `415` with no body (any other `content-type`, `application/grpc`
  included), each with `Connection: close`, and the connection closes. No `Upgrade: h2c`, as before.
- **The reading approach.** `Surl.Extended.Protocol.Grpc.UnitLibrary` references
  `Surl.HttpMessage.UnitLibrary`: its head reader (`HttpConnectionReader`, `HttpRequestHeadLineReader`),
  request-line and field parsers, body framing (`Content-Length`, chunked) and the head redactor are
  the HTTP/1.x message machinery ADR-0070 moved into the library the HTTP, WebSocket and RTSP servers
  share, with the same limits (ADR-0006) and the head timeout. It is a horizontal library already in
  ADR-0002 decision 3's table (referencing only `Surl.Protocol.Abstractions.UnitLibrary`), so no table
  row is added and no cycle is possible; ADR-0002's header gets a one-line "Amended" note, as the HTTP
  proxy's did (BL-2870). `ProtocolIsolationTests` needs no per-server entry: it allows every protocol
  server to reference `Surl.HttpMessage`. A hand-written minimal reader is rejected: it would be a second
  parser to keep as strict as the first. `Surl.HttpServing` is not referenced: this server serves no
  files and needs no content library.
- **Serving a call.** Authentication is decision 7's, through the same `IHttpAuthenticationSession`
  (the `authorization` field, the plain-text rule, `--allow-anonymous`; `Challenge` is Trailers-Only
  `UNAUTHENTICATED` with `www-authenticate` in the response headers, HTTP status still 200, as over
  HTTP/2). The request body is read whole first (`Content-Length` or chunked, bounded by decision
  8), then the call runs, so the one difference from HTTP/2 is that `Chat` replies only after the client has
  finished sending; HTTP/1.1 offers no dependable interleaving, and browsers do not stream requests
  either (PROTOCOL-WEB "Bidi-streaming"). The response is `HTTP/1.1 200 OK` with `Transfer-Encoding:
  chunked` (each frame is a chunk, so a server-streaming reply arrives as it is written); an
  `Expect: 100-continue` is answered as `Surl.Protocol.Http` answers it. Keep-alive serves further
  requests on the connection until `--idle-timeout`, `--max-time`, the client's `Connection: close`
  or an error that ends it. Header names may be mixed case (PROTOCOL-WEB "HTTP wire protocols"); the
  trailers block's are lower-case.
- **Deadlines, faults, shutdown.** `grpc-timeout` is read as decision 5 says. A fault's `drop` closes
  an HTTP/1.1 connection with no response, and `delay` and `error` are as over HTTP/2. A call open at
  shutdown ends with a trailers frame `UNAVAILABLE` `server shutting down` then the connection closes
  (HTTP/1.1 has no `GOAWAY`; PROTOCOL-WEB "HTTP/2 related behavior": go-away is not used), or closes with the
  last chunk unwritten when a reply was cut off mid-write.
- **`grpcs`.** ALPN offers `h2` and `http/1.1` (decision 0 offered `h2` alone). A client that offers
  none, or whose list holds only `http/1.1`, is served by the first-bytes sniff above; one that offers
  neither gets the platform's `no_application_protocol` as before. BL-2871 made the offer (`TlsApplicationProtocols`, `Surl.Networking`). A client that agreed `h2` is served as HTTP/2 only; one that agreed `http/1.1` or nothing is told apart by its first bytes, so under TLS-SRP, which never agrees `h2`, a client that agrees `http/1.1` and sends the preface is still served HTTP/2. Native gRPC over `http/1.1` is the `415` above.
- **CORS is out.** A browser's preflight `OPTIONS` is `405` with `allow: POST`, and no
  `access-control-*` field is sent: it widens who may call the server, so it is off until a later
  decision adds it as an option (secure by default, root `CLAUDE.md`). The stand-in use that matters,
  a test suite's own HTTP client posting frames straight to the server, needs none.

### 14. What the event stream shows, faults and hosts

- **Event stream.** No event type is added. A gRPC-Web call is one exchange: `ExchangeStartedEvent`
  and `ExchangeEndedEvent`, `ExchangeBytesEvent`s with the credentials withheld (`authorization`,
  `cookie` and the other `HttpWithheldHeaderNames` fields in an HTTP/1.1 head and in an HTTP/2 header
  block alike), `LoginJudgedEvent` and `FaultAppliedEvent` as for a native call. The exchange log's
  line is decision 4's, naming the form: `gRPC-Web call <target> (<binary|text>, HTTP/<1.1|2>),
  metadata: <names>`, and its end `... ended <status name>`. A test or an agent recognises a gRPC-Web
  call by that line and by the request bytes it already sees in `ExchangeBytesEvent`s; a request's
  statuses are the `grpc-status` it reads from the trailers frame or the headers.
- **Faults apply unchanged.** `GrpcCallFaults` asks the plan once per call naming a served method, with
  `command` the method name and `path` the target, for gRPC-Web as for a native call, the scheme
  being `grpc` or `grpcs`; an `error` rule's status is Trailers-Only (a call with no message written),
  and rule scoping by `account=` works as before. No fault field is added.
- **Hosts.** Nothing new is configured: `grpc://127.0.0.1:0/` and `grpcs://` listen URLs in
  `SurlServerOptions` (`Surl.Api`), `start_server` (`Surl.Mcp`), the command line and the `-K` file
  serve gRPC-Web as soon as the library does, with the same stores (none), accounts and faults, so
  a browser-style test (an `HttpClient` posting a frame, or a JS gRPC-Web client against a
  `Surl.Api` instance on port 0) needs no setup beyond starting the server. `surl --aihelp grpc` gains
  the content types, both HTTP versions, the trailers frame, `grpc-web-text` and the CORS note, with
  one example (BL-2761).

### Implementation notes (amendment 2, BL-2758, 2026-12-12)

Two points the code settles that the decisions above left open, both decided by Claude under Stewart's delegation:

- **The encoded bound** of decision 12 is `4 * ceil(--max-filesize / 3)` characters: the base64 of a body of exactly `--max-filesize` bytes, so a call at the limit is not refused for its own padding.
- **A gRPC-Web call open at shutdown over HTTP/2** after its Response-Headers ends with the `UNAVAILABLE` `server shutting down` trailers frame as one last `DATA` frame carrying `END_STREAM` (BL-2877), then the connection's `GOAWAY`, as over HTTP/1.1. Before any message the call is Trailers-Only as for a native call. A reply cut off mid-write is `RST_STREAM` `CANCEL` as before.

### Implementation notes (amendment 2, BL-2877, 2026-12-12)

Decided by Claude under Stewart's delegation.

- **The farewell DATA never waits for window.** Http2RequestStream.TryWriteFarewellDataAsync takes room for the whole frame from the stream's and the connection's send windows at once (Http2SendWindows.TryTake, all or nothing) and writes it within FarewellWriteDeadline. A cancelled exchange has stopped reading the client, so no WINDOW_UPDATE can arrive and waiting could only run out the deadline. When the windows (or one frame, 16384 bytes) cannot hold the frame it writes nothing and returns alse, and the call resets the stream RST_STREAM CANCEL, as for a reply cut off mid-write. Surl.Http2 knows nothing of gRPC: the frame's bytes are the caller's.
- A text call's frame is its base64, in the same one write.

### Implementation notes (amendment 2, BL-2759, 2026-12-12)

Decided by Claude under Stewart's delegation. PROTOCOL-WEB ("HTTP wire protocols", downloaded verbatim from `master` on
2026-12-12, SHA-256 `4363DBEEAFC2F47A116710F35706AC89E53A0D69C10C80D5FD4A9C8B5CC7ADD6`) says to "use EOF (end of body) to close
the stream" and that header names may be mixed case over HTTP/1.1; it does not choose a body framing.

- **The reply is chunked, not close-delimited.** Decision 13's `Transfer-Encoding: chunked` stands: it keeps the connection
  for keep-alive (RFC 9112 section 6.3 would otherwise need `Connection: close` after every reply) and lets a server-streaming
  reply arrive frame by frame. Each frame the call writes is one chunk and the trailers frame is the last chunk before
  `0 CRLF CRLF`. A Trailers-Only answer is `200` with `Content-Length: 0`. The head fields are written lower-case in the
  order of the HTTP/2 header block (`content-type`, `grpc-accept-encoding`), then `Transfer-Encoding` or `Content-Length`,
  then `Connection: close` when the connection is to close.
- **One call reads one request.** `Surl.HttpMessage`'s `HttpConnectionReader` reads each head (the first within the first head
  clock) and the body, whole, before the call runs: a `Content-Length` body or a chunked one decoded as RFC 9112 section 7.1
  says (chunk extensions and a trailer section are read and dropped). The body is held to `--max-filesize` (a text body to its
  base64 length, decision 12); a body past it is not read further, the call ends `RESOURCE_EXHAUSTED` `call larger than the
  limit` and the connection closes after the answer.
- **Statuses.** `405` (`Allow: POST`), `415` (any `content-type` that is not gRPC-Web), `400` (a body framing that cannot be
  read, malformed chunks, a later head that is malformed), `431`, `408` (a head that stalled after its first byte), `505` (a
  later head naming another major version), each with `Content-Length: 0` and `Connection: close`. A first head that is not
  a request line at all, or names another major version, is decision 0's `GOAWAY` `PROTOCOL_ERROR`; bytes that do not start
  with a method token are never read as HTTP/1.1.
- **`Expect: 100-continue`** is answered `HTTP/1.1 100 Continue` once the head is judged, before a body is read. No curl byte is
  pinned: every byte above is written from the RFCs and PROTOCOL-WEB.
- **Redaction.** A connection's received bytes are redacted by `Surl.HttpMessage`'s head redactor when the first bytes are not
  the HTTP/2 preface, by `Http2RequestBytesRedactor` when they are (`GrpcConnectionBytesRedactor`).

### Alternatives considered (amendment 2)

- **A gRPC-Web option, or a separate `grpcweb://` scheme.** Rejected: nothing about it widens what a
  peer may do, the content type already names it, and a scheme would make a test choose one server
  per client style.
- **Trailers-Only as a trailers frame in the body.** Rejected: PROTOCOL-WEB keeps Trailers-Only as the
  gRPC protocol has it, and clients read `grpc-status` from the headers there.
- **`grpc-web-text` out.** Rejected: browsers' XHR clients depend on it (PROTOCOL-WEB "Design goals"),
  base64 is in the BCL, and a test stand-in for a browser must answer what the browser asks.
- **Stream the HTTP/1.1 request body into `Chat`.** Rejected: no HTTP/1.1 client interleaves
  dependably, and reading the whole body keeps one code path for limits.
- **CORS on by default.** Rejected: secure by default; a later option may add it.

### Consequences (amendment 2)

- Today a `--grpc-web` call over HTTP/2 prior knowledge gets `content-type: application/grpc`,
  `grpc-status: 12`, `content-type not served` (the Surly report, item 11); after BL-2758 it gets the
  frames, and after BL-2759 the same over HTTP/1.1.
- The work is filed in dependency order: BL-2758 (HTTP/2 frames, text and binary, byte for byte),
  BL-2759 (HTTP/1.1 reading through `Surl.HttpMessage`, the `.csproj` reference), BL-2871 (`grpcs`
  offers `http/1.1` in ALPN), BL-2870 (the `Grpc.md` matrix rows and ADR-0002's "Amended" note), then
  BL-2760 (`Surl.Api` and `start_server` tests), BL-2761 (`--aihelp grpc`) and BL-2762 (the Curl port's
  client as an `Integration` test). The row is FR-100 in `Documentation/Product/Requirements.md`.


## Amendment 3: a test scripts its own unary methods through the `grpc` store (BL-2902, 2026-12-12)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12.

**Amends:** decision 1 ("no user `.proto` services") and decision 3's last row (a `:path` naming no served service or method):
a service or method a test scripted is served too. Everything not named here holds byte for byte; with no method scripted every
call is answered as before.

**Oracle.** The specification (ADR-0083 decision 1): no new byte is pinned. A scripted reply is the Length-Prefixed-Message and
the trailers PROTOCOL-HTTP2 and PROTOCOL-WEB already give every method; the status is `statuscodes.md`'s 0 to 16. No upstream
curl or Curl port output is evidence here.

**Need.** The Surly recipe `grpc-web-call-a-grpc-web-service-in-csharp` calls `greet.v1.Greeter/SayHello` and needs a chosen
answer message, and for an empty name a chosen `grpc-status` and `grpc-message` (BL-2898, `SurlyRecipeGrpcWebCallTests`).

**Decision.** One mechanism, the one ADR-0201 and ADR-0205 already use for scripted HTTP answers and the TELNET conversation, so
every host reaches it with no new surface:

1. **A `grpc` store**, `new StoreName("grpc")` (no `StoreKind` member), held when a `grpc` or `grpcs` listen URL is served,
   over one `GrpcScriptedMethods` per instance (`ComposedProtocolServices.RegisterGrpcScriptedMethods()`, given to the one
   `GrpcProtocolServer` and so to `GrpcStreamHandler`, on HTTP/2 and on HTTP/1.1 gRPC-Web alike).
2. **`add_method`** (seed): `service` and `method` (required; letters, digits and `_`, and `.` in a service; at most 255
   characters), `message_base64` (Text holding base64, as `add_route`'s `body_base64`: the reply's protobuf bytes, up to 1 MiB
   decoded, the length checked before decoding; the store never parses a schema), `status_code` (Integer 0 to 16, default 0),
   `status_message` (Text up to 1024 characters; refused with status 0) and `keep_on_reset` (Flag). A refusal is the store's own
   (`StoreOperationRefusedException`) and names the argument, never its value. **`list_methods`** (list) gives each method's
   service, name, status, message and message size.
3. **What a scripted method answers.** It is unary (a client sending no or several request messages is answered `request
   cardinality violation` as for any unary method); whatever the request holds, it writes the one reply message and returns the
   status. With `message_base64` given the message is that, even empty. With none and status 0 it is one empty message (the
   proto3 default). With none and a failing status there is no message, so the answer is Trailers-Only (`grpc-status` and
   `grpc-message` in the headers; in gRPC-Web too). With both a message and a failing status the message is sent and then the
   status ends the call.
4. **Lookup.** A scripted method is asked before the built-in services, so a test may script `surl.test.Echo/Echo` too. A service
   that has a scripted method but not the method asked is `unknown method`; otherwise as before. Methods are found at each call,
   so one added after a connection opened (or re-added with other bytes) answers its next call. Adding a service and name already
   scripted replaces it in place. Reflection does not list scripted services (no descriptor is known).
5. **Reset, snapshot, restore.** Reset drops the methods not `keep_on_reset`, snapshot and restore carry all of them (size: the
   reply bytes). The change events are `Seeded` (name `service/method`, size the reply bytes), `Reset` and `Restored`.
6. **Hosts.** `surl` and the `-K` file take `--seed 'grpc:add_method;service=greet.v1.Greeter;method=SayHello;message_base64=CgtIZWxsbywgQWRhLg%3D%3D'`
   (the `=` of base64 padding is percent-encoded in a seed item); `Surl.Api` takes the same string in `SurlServerOptions.Seeds` or
   calls `RunStoreOperationAsync(new StoreName("grpc"), "add_method", ...)`; `surl-mcp`'s `start_server` takes it in `seeds`; the
   control endpoint and `run_store_operation` take the arguments as JSON. Nothing is added to `SurlServerOptions`, the command
   line or the tools: ADR-0201 decision 6 already carries seeds to each.
7. **Limits.** At most 1000 methods; a seed item stays at 4096 characters, so a larger message is added after start. No streaming
   scripted method, no per-request matching and no request recording: the event stream already shows each exchange. Those would be
   additions to `add_method`, never a change of what is here.

**Secure by default.** Nothing is scripted until asked; scripting widens no login or limit and an answer is only what a test
chose.

**Consequences.** The recipe call is provable through `Surl.Api` alone (`SurlyRecipeGrpcWebCallTests`), BL-2898 can finish, and a
recipe's `HttpListener` goes. `--aihelp grpc` gains the paragraph and an example that runs as shown.
