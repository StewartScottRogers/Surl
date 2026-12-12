# ADR-0212 — The OTLP/HTTP receiver the HTTP server hosts: traces, metrics and logs kept in the `otlp` store

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2641, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 23).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3,
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md), [ADR-0164](ADR-0164-how-a-test-reads-back-the-mail-store-the-content-store-and-the-message-bus-and-finds-a-store-change-by-name.md)
  (reads publish nothing and consult no fault), [ADR-0186](ADR-0186-the-http-servers-own-4xx-and-5xx-refusals-carry-a-short-fixed-text-body.md)
  (the short text bodies), [ADR-0195](ADR-0195-the-hosts-reset-snapshot-and-restore-a-chosen-set-of-stores.md) (chosen stores),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store is an `ISurlStore`),
  [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) (routes; decision 9 is the interim `200`),
  [ADR-0211](ADR-0211-the-oauth-2-0-and-openid-connect-provider.md) and
  [ADR-0213](ADR-0213-the-webdav-server.md) (the models for shape and for a feature's own store).
- **Amends:** ADR-0002 decision 3's table (one row and one reference; see decision 1).
- **Acted on by:** BL-2642 (project, protobuf reader, traces), BL-2643 (metrics and logs), BL-2644 (HTTP hosting), BL-2645
  (the `otlp` store), BL-2646 (`--otlp-receiver`, `--otlp-path-prefix`), BL-2647 (`Surl.Api`, `surl-mcp`), BL-2648
  (`--aihelp`), BL-2649 (upstream curl pins).
- **Oracle:** the OpenTelemetry Protocol Specification, OTLP/HTTP section (paths `/v1/traces`, `/v1/metrics`, `/v1/logs`;
  content types `application/x-protobuf` and `application/json`; the request body is the `Export*ServiceRequest`; the success
  body is the `Export*ServiceResponse`; failure body is a `google.rpc.Status`; `400` for non-retryable bad data; `429`, `502`,
  `503` and `504` are retryable and may carry `Retry-After`; gzip `Content-Encoding`; the JSON mapping rules: lowerCamelCase
  keys, hex `traceId` and `spanId`, enums as integers, 64-bit integers as decimal strings or numbers, unknown fields ignored),
  and `opentelemetry-proto`'s `common/v1/common.proto`, `resource/v1/resource.proto`, `trace/v1/trace.proto`,
  `metrics/v1/metrics.proto`, `logs/v1/logs.proto` and the three `collector/*/v1/*_service.proto` files, for field numbers.
  Pinned upstream curl 8.21.0 (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, `--help all` read 2026-12-11) has `--json`,
  `--data-binary` and `-H`, but no `--otel-endpoint`; that option is the Curl port's, is named in
  prose only, and the port is never a client (ADR-0210 decision 2, kind A). Upstream curl posts the exports, so the HTTP
  exchange is measured with `Record-CurlExchange.ps1` before any byte is pinned (decision 11). This ADR pins no byte `surl`
  sends beyond what the specification fixes.

## Context

The book's `otel-trace-transfers-with-opentelemetry` recipe and its agent twin, and its "Protocols to Come" entry (score
8.30), want a collector that is real enough for an exporter to talk to and that shows a test what it was sent: trace id, the
`traceparent` curl sent, and the timings. Today the recipe's collector refuses the export with `401` (or `405` with
`--allow-anonymous`). Read from source on 2026-12-11:

- `HttpRequestAnswerer` decides every answer for HTTP/1.x, HTTP/2 and HTTP/3. Its order is the login, a fault rule's chosen
  error and the upload limit, the routes (ADR-0201), then the content store; `POST` is `405` with `Allow` unless a route or a
  later feature claims it (ADR-0213 decision 2 places WebDAV after the routes).
- ADR-0201 decision 9 says that until this receiver lands the OTLP recipes' `200` is a route
  (`method=POST;path=/v1/traces;status=200`, and the two other paths), whose `read_requests` shows the exported body. It does
  not decode, does not answer in the request's encoding for protobuf, and keeps nothing a test can query by span.
- The `grpc` server's `ProtobufReader` is in an extended server (`Surl.Extended.Protocol.Grpc`), which no other library may
  reference (ADR-0002).
- A `--fault error;path=...;status=503` answers the chosen status with the short text body of ADR-0186 and no `Retry-After`; a
  route's `headers=Retry-After: 1` can add the field (ADR-0201).

## Decision

### 1. Placement (kind A, one horizontal library)

- `Protocols/Http/Surl.Otlp.UnitLibrary` and `.UnitTests` (BL-2642 onward). It holds: a minimal protobuf wire reader
  (varint, fixed32, fixed64, length-delimited, groups refused, unknown fields skipped, every failure a named result and never
  an exception), the trace, metrics and logs decoders for protobuf and for OTLP JSON (`Utf8JsonReader` only, no reflection
  serializer, so it is native AOT-safe), the response writers, `OtlpReceiver` (one method: path, content type, content
  encoding and body in, status and body out), the records of decision 5, and `OtlpBook` (decision 6's state). It has no
  socket, no `HttpRequest` and no `HttpAnswer`: the HTTP server maps both ways, so the library never learns which HTTP version
  carried the request. It receives its time from `TimeProvider`.
- References: `Surl.Protocol.Abstractions.UnitLibrary` only (events, the store operation types). `Surl.Protocol.Http.UnitLibrary`
  may reference it, and `Surl.Composition.Stores.UnitLibrary` registers the store from it (it already references the libraries
  whose state it holds). No other protocol server references it, and it never references a protocol server.
- **The protobuf reader is copied, not shared.** Copying code from `Surl.Extended.Protocol.Grpc`'s `ProtobufReader` is allowed
  (code is not a verdict, ADR-0003) and the tests are new. A shared `Surl.Protobuf` library was weighed and refused: the two
  readers want different failure shapes (the gRPC server throws inside a call, this one returns named results), a shared
  library would have to be referenced by an extended server and an original one, and the reader is about 100 lines. If a third
  user appears, extracting it is a later ADR.
- ADR-0002 decision 3's table gains the row `Surl.Otlp.UnitLibrary (ADR-0212)` and `Surl.Protocol.Http.UnitLibrary` may
  reference it. BL-2642 adds the `ProtocolIsolationTests` row and BL-2644 the HTTP server's reference. `Surl.slnx` is edited
  by BL-2642 only.
- The library is kind A, not an extended server, has no scheme, and is not touched by `SURL_EXTENSIONS=0` (ADR-0210
  decision 4).

### 2. The option

- `--otlp-receiver` is a flag with no argument. With it the HTTP server (HTTP/1.1, HTTP/2 and HTTP/3: the three versions share
  one `HttpRequestAnswerer`, one receiver is shared by every HTTP version on the instance) answers `POST` on three paths
  under the prefix:
  `<prefix>/v1/traces`, `<prefix>/v1/metrics`, `<prefix>/v1/logs`. The prefix is empty by default, so the defaults are exactly
  the specification's. `surl --allow-anonymous --otlp-receiver http://127.0.0.1:4318/` is the usual command line (4318 is the
  specification's port, and the user still names the listen URL; no port is chosen for them).
- `--otlp-path-prefix <path>` sets the prefix, for a base URL such as `http://host:4318/otel` (an exporter appends `/v1/...`
  to its base). It starts with `/`, has no `?`, `#`, `..`, percent sign or trailing `/` (a trailing one is dropped), and is at
  most 128 bytes. It is accepted only with `--otlp-receiver`. Refusals are exit 2 (`SurlExitCode.FailedInit`) with
  `surl: option <name>: <reason>`: `--otlp-receiver` without an `http://` or `https://` listen URL
  (`needs an HTTP listen URL`), a bad prefix, and a prefix without the receiver. No new `SurlExitCode` member.
- Categories `http` and `testing`; `-K` file lines of the same names. No warning is written: the receiver stores nothing past
  decision 6's bounds, in memory, and is behind the login (decision 3). Off until the option is given; a default run is
  byte-for-byte today's behaviour (ADR-0210 decision 4).
- The configuration only grows (root `CLAUDE.md`): no existing option is repurposed. No option turns on gRPC.

### 3. Where it sits in the answer, and the answers

- Order, extending ADR-0201's and ADR-0213's: login, fault rule and upload limit, routes, **OTLP receiver**, then the content
  store. A request the login refuses never reaches the receiver (so, as for every HTTP path, an anonymous run needs
  `--allow-anonymous` or `-u`; an exporter sets `Authorization` through its own headers setting). A `--route` for the same
  path overrides the receiver, which keeps ADR-0201 decision 9's form valid, and gives a test the `Retry-After`: a route
  `method=POST;path=/v1/traces;status=503;headers=Retry-After: 1;times=2` answers twice, then the receiver takes over. A
  `--fault error;path=/v1/traces;status=503` answers before the receiver and the sink receives nothing (decision 8).
- Only the three exact paths are claimed. `POST` is answered as below; any other method on one of them is `405` with
  `Allow: POST` and the ADR-0186 text. Every other path, with or without the receiver, is answered exactly as today.
- **Content type.** The media type is compared case-insensitively and without parameters (`application/json;
  charset=utf-8` is JSON). `application/x-protobuf` is protobuf. Anything else, or none, is `415` with the ADR-0186 text
  (`415 Unsupported Media Type\n`); no export is stored. (`application/protobuf` is not accepted: the specification names
  `application/x-protobuf`, and a stand-in that is strict shows an exporter's mistake.)
- **Content encoding.** None and `identity` are read as they are. `gzip` is decompressed with `System.IO.Compression` and
  never more than 16 MiB of output is produced. Any other `Content-Encoding` is `415`. A body that is not valid gzip is `400`.
  A decompressed size or a plain body above 16 MiB is `413` (the HTTP server's own upload limit applies first, as to any
  request body). The receiver's responses are never compressed.
- **Success.** `200` with the empty `Export*ServiceResponse` in the request's encoding and `Content-Type` equal to the
  request's media type (without parameters): zero bytes for protobuf (`Content-Length: 0`), `{}` for JSON. Surl never answers
  a partial success: `partialSuccess` is never sent, and a record that decodes is kept.
- **Malformed body, `400`.** A body that is not decodable (a truncated varint, a wire type that does not match the field, a
  length past the end, a group, an id that is not 16 bytes (trace) or 8 bytes (span), JSON that is not an object, a `traceId`
  or `spanId` that is not the right number of hex digits, an enum that is not an integer, a number out of range, nesting past 64
  levels) is `400` with a `google.rpc.Status` body in the request's encoding and `Content-Type`, as the specification's
  failure rule says (protobuf: `code` 3 and a `message`; JSON: `{"code":3,"message":"..."}`). The message is one of a fixed set
  of strings naming the reason (`truncated varint`, `wrong wire type`, `wrong id length`, ...) and never echoes input. This
  is the one place the specification, the oracle, overrides ADR-0186's plain text: the specification names the body, and an
  exporter reads it. `413` and the gzip `400` use the same Status body; `405` and `415` have no encoding to answer in and use
  ADR-0186's text. Nothing from a rejected export is stored, and the sink is never called.
- Unknown fields are ignored in both encodings (the specification requires it). Lenient in what is not an error: a zero
  trace id or span id, an end time before the start, and an empty export (a request with no spans) are kept as sent and
  answered `200`.
- `HEAD`, `GET` and the rest of the methods on the three paths are not receiver business (above).

### 4. What it is not

- Not a forwarder: nothing is sent on to another collector, ever. A test that needs a downstream sends from its own exporter.
- Not OTLP over gRPC. `application/grpc` on `POST /opentelemetry.proto.collector.trace.v1.TraceService/Export` belongs to the
  extended `grpc` server (the Curl port's scheme; ADR-0083) and is possible later work there.
  An extended server may not reference `Surl.Otlp` (ADR-0083), so that work would copy the decoders.
  A separate ADR decides it if it is asked for.
- Not a processor, sampler or exporter pipeline: no batching, no filtering, no tail sampling, no aggregation of metrics.
- Not a store of profiles (`/v1/profiles`) or of any signal outside traces, metrics and logs. Those paths are not claimed.

### 5. What is kept

The receiver keeps decoded records, not the request bytes. (The exchange recording of the HTTP server, ADR-0182, already
holds the bytes under its own bound.) Each export becomes records that carry the export's `sequence` (a number starting at 1,
shared by the three signals), the `signal`, the instant received (`TimeProvider`), the `encoding` (`json` or `protobuf`), the
request path, the resource's attributes, and the scope's name, version and attributes.

An attribute is a key and a typed value: `string`, `int`, `double`, `bool`, `bytes` (base64), `array` or `kvlist` (nested
values, nesting up to 64). Reads show a value as JSON of its type.

- **Spans.** Trace id and span id (lowercase hex), parent span id (empty for a root), trace state, flags, name, kind (the
  `SpanKind` name), start and end in Unix nanoseconds (decimal text, because a JSON number loses precision), attributes,
  status code (`unset`, `ok`, `error`) and message, events (name, time, attributes) and links (trace id, span id, trace
  state, attributes). Dropped counts are kept as the numbers sent.
- **Metrics.** One record per metric: name, description, unit, type (`gauge`, `sum`, `histogram`, `exponential_histogram`,
  `summary`), and for a sum its aggregation temporality and monotonic flag. Data points to the depth that tests need: every
  type keeps attributes, start time and time, and `gauge` and `sum` keep the value (`int` or `double`); `histogram` keeps
  count, sum, minimum, maximum, bucket counts and explicit bounds; `exponential_histogram` and `summary` keep count and sum
  only. Exemplars, flags and `ExponentialHistogram` buckets are decoded for correctness and then dropped. This depth is
  decided now and can only deepen later (a field is added, none removed).
- **Logs.** Time and observed time (Unix nanoseconds), severity number and text, body (a string body as itself; any other
  `AnyValue` as JSON text), attributes, trace id, span id, flags and the event name.
- **Bounds.** Memory only, never on disk (as with `--directory`, the store is not blocked by a disk share). At most 10,000
  span records, 10,000 metric records and 10,000 log records are held; past one the oldest of that signal are dropped first.
  A read reports `dropped` (how many were lost to the bound since the last reset), so a test knows its search is partial. One
  export is at most 16 MiB (decision 3), so the store holds a bounded amount; a snapshot past the 256 MiB all snapshots share
  (FR-061) is refused as for any store.
- **Reads** are the operations of decision 6. Every record carries `sequence` so a test asks for what came after the last
  one it saw.

### 6. The `otlp` store (stand-in answer 1 to 3)

1. **Store.** A new in-memory `otlp` store (ADR-0200) on `Surl.Composition.Stores`, held only by an instance with a receiver
   (BL-2645 registers it from `OtlpStoreRegistration`; `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists it). It is
   held in memory even with `--directory`. A path written by one protocol is readable by the others where the job matches: an
   export posted over HTTP/1.1, HTTP/2 or HTTP/3 is read from the same store, and an exported span's `traceId` is the one a
   test finds in the HTTP exchange's `traceparent` request field, which is how the book's recipe ties curl's span to the
   request.
2. **Operations**, data served by every host's generic `list_store_operations` and `run_store_operation` and by the control
   endpoint's `POST /v1/stores/otlp/operations/{operation}` (no new host code, ADR-0200 decision 5). Reads publish nothing and
   consult no fault (ADR-0164). Each read takes `after` (a sequence; default 0), `limit` (1 to 1000; default 100), and its own
   filters, ANDed:
   - `read_spans`: `trace_id`, `span_id`, `name`, `name_contains`, `service_name` (the resource's `service.name`), `kind`,
     `status`, `attribute` as `key=value`;
   - `read_metrics`: `name`, `name_contains`, `type`, `service_name`;
   - `read_logs`: `severity_min` (a severity number), `body_contains`, `trace_id`, `service_name`, `attribute`;
   - `list_exports`: `signal`; one summary per export (sequence, signal, encoding, path, time, resource attributes, record
     count), kept to the same bound as the records they describe;
   - `add_export`: `signal` (`traces`, `metrics`, `logs`), `content_type` and `body` (bytes), decoded by the same code as a
     posted export and refused with its reason when malformed. This is the seeding operation: a test (or `--seed
     otlp:add_export;...`, with ADR-0201's `body_base64` form for bytes) puts spans in before the code under test reads them,
     with no HTTP client;
   - `clear`: empties the store and the drop count, as a reset does, but only this store.
3. **Seed, reset, snapshot.** Seed with `add_export`. Reset empties every record, export summary, the drop count and the
   sequence (back to 1), so a test never inherits spans. A snapshot holds all of them, a restore puts them back into the
   instance that took it, and both follow ADR-0195's choice of stores (`otlp` is a store name). A reset between tests is
   therefore `ResetAsync` on the instance, with no glue.

### 7. Events (stand-in answer 2)

Every exchange is already an exchange event of the HTTP server. Each accepted export publishes one `StoreChangedEvent` for
store `otlp`, change `Written`, `Name` `<signal>/<sequence>/<record count>` (for example `traces/12/3`: signal `traces`,
`metrics` or `logs`; the record count is spans, metrics or log records of that export), and `ByteCount` the decoded request
body size. `add_export` publishes `Seeded`, `clear` and a reset `Reset`, a restore `Restored`, each with `Name` `otlp`. A
rejected export publishes no store event (the exchange event shows it). No new `SurlEvent` kind and no new `StoreChange`
member is added (ADR-0171 is not triggered). Recording, assertions, `Surl.Mcp`, the control endpoint and hooks subscribe to
the one stream; a test waits for an export with `WaitForEventAsync` on `StoreChangedEvent` of store `otlp`, then reads.
Attribute values and log bodies are never in an event.

### 8. Faults (stand-in answer 4)

- `error` applies to the three paths through `path=`, as to any HTTP path, and answers before the receiver, so
  `--fault 'error;path=/v1/traces;status=503'` makes an exporter retry and the sink receives nothing. For a retry with
  `Retry-After`, the route of decision 3 (`times=2`) is the form; the fault answer has no such field. `status=429`, `502`, `503` and `504` are what
  OTLP's retry rules call retryable, and `400` is what it calls final.
- `delay` and `drop` apply to the same paths, so a test sees an exporter's timeout and its reconnect.
- `refuse-login` applies at the login in front of the receiver, as to any HTTP request. `out-of-space` does not apply (the
  store is memory-only and bounded).

### 9. Time and randomness (stand-in answer 5)

The only clock use is the instant an export was received, from the injected `TimeProvider`; nothing reads `DateTime.UtcNow`.
Nothing is random: ids and times in the records are the exporter's. A test that fakes the clock gets the same `received` every
run, which is how the `list_exports` read is asserted.

### 10. The three hosts and `--aihelp`

- `surl`: `--otlp-receiver` and `--otlp-path-prefix` (BL-2646), each with its `OptionArgumentType`, categories `http` and
  `testing`, and the refusals of decision 2.
- `Surl.Api`: `SurlServerOptions.OtlpReceiver` (a `bool`) and `OtlpPathPrefix` (a `string?`), with XML doc comments, added and
  never repurposed; a prefix the option refuses is an `ArgumentException`. A test posts through the fake listener and reads
  with `RunStoreOperationAsync` (BL-2647).
- `surl-mcp`: `start_server`'s `arguments` take `--otlp-receiver` and `--otlp-path-prefix`, so no new tool; the store is read
  with `list_store_operations` and `run_store_operation` (`read_spans`, and the rest). The tool's description names the store.
- The control endpoint reaches the store through its generic operations route; it has no OTLP-specific route.
- `--aihelp`: the `http` topic gains the receiver (BL-2648): the option, the three paths, the two content types, the `200`,
  `400` and `415` answers, and the store's operations. No new protocol topic: the receiver is not a scheme. Its example serves
  the receiver and shows upstream curl's `curl --json @span.json http://.../v1/traces` and the read of the span back.

### 11. How upstream curl is measured (BL-2649)

Upstream curl posts a JSON export with `--json @file` (which sets `Content-Type: application/json` and `Accept:
application/json`) and a protobuf one with `--data-binary @file.pb -H "Content-Type: application/x-protobuf"`. Before BL-2649
pins a byte, `Record-CurlExchange.ps1` records each request against the pinned build. The tests check curl's exit code (0),
the `200`, the empty body (zero bytes for protobuf, `{}` for JSON), and the record the store keeps, for a JSON trace export, a
protobuf trace export, a JSON metrics export and a JSON logs export, and then the failure forms: a `--data-binary` with
`Content-Type: text/plain` (`415`, curl exit 0 without `-f` and exit 22 with it), a truncated protobuf body (`400` and its
Status body), and a gzip body (`--data-binary @file.gz -H "Content-Encoding: gzip"`) accepted. The Curl port and its
`--otel-endpoint` are never used. Payloads are written by hand from the specification's field numbers.

## Consequences

- An exporter (the OpenTelemetry SDK or collector, or upstream curl) can send to `surl` and a test reads spans, metrics and logs
  back by trace id, name, severity or attribute, through all three hosts, with no collector process and no Python.
- The recipe's `401` goes away, and ADR-0201's route form stays as the way to script a `Retry-After`.
- One library and one store are added, and the HTTP server gains one opt-in collaborator, which with no option is absent.
- Two protobuf readers exist in the solution until a third user justifies sharing one.
- gRPC export is not served; an exporter that speaks only `grpc` needs the `grpc` server or the HTTP export setting.

## Alternatives considered

- **A route with `200` only (ADR-0201).** Kept as the interim and as the way to script retries, but it neither decodes nor
  answers an encoding-correct body nor offers a query by span.
- **Keep the raw bodies only.** Smaller, but every test would decode protobuf itself; the point of the receiver is that it does.
- **Keep every field of every message.** Exemplars and exponential-histogram buckets would double the library for no test the
  book names; decision 5 can deepen.
- **A shared `Surl.Protobuf` library.** Refused in decision 1.
- **A path option per signal.** The specification fixes the three paths; only a prefix is needed for a base URL, so one option.
- **Reply `200` with `partialSuccess` for a bad record.** A stand-in that answers whole exports makes a test's assertion
  simple; a malformed export is `400`, as the specification says.
- **An `error` fault field for `Retry-After`.** Routes already carry headers and a `times` count; adding a second way is not
  needed.

## Amendment 2026-12-11 (BL-2643): JSON reads through `JsonDocument`, an `AnyValue` can be `none`, and what metrics and logs keep

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"). This records two changes BL-2642 made that the
decisions above do not say, and what BL-2643 decided for metrics and logs. The oracle is unchanged: the OTLP specification and
`opentelemetry-proto` (`metrics.proto`, `logs.proto`, `common.proto` and the JSON mapping).

1. **Decision 1 says `Utf8JsonReader` only; the library uses `JsonDocument`.** `JsonDocument.Parse` with `MaxDepth` 512 turns bad
   JSON and nesting past the limit into one named failure (`InvalidJson`), reads each member of a message from a table of
   camelCase names, and is no less native AOT-safe than `Utf8JsonReader`: it uses no reflection serializer. The request bodies
   are bounded (decision 3: 16 MiB), so the document's memory is bounded too. `OtlpJsonDocuments.Parse` is the one place a
   body is parsed, for all three signals.
2. **An `AnyValue` with nothing set is type `none`.** Decision 5 lists seven attribute types; an `AnyValue` with no member set
   is valid protobuf and valid JSON (`{}`), and is kept as `none` (empty text) rather than refused or turned into an empty
   string. A log record whose body is `none` has `BodyType` `none` and an empty `Body`.
3. **Metrics: `Type` is `none` when a metric names no data.** A `Metric` whose `oneof data` is unset is kept (name, description,
   unit, no points) as type `none`, not refused. When two members of the `oneof` arrive, the last one sent wins and replaces the
   earlier whole, as protobuf's rule for a `oneof` says (the JSON mapping is read the same way).
4. **Metrics: what a data point holds, and when a member is empty.** `OtlpDataPoint` has attributes, start time and time (decimal
   text, `0` when not sent); `ValueType` (`int`, `double`, or `none`) and `Value` for a gauge or sum (`int` is the `sfixed64`
   read as signed, `-5` stays `-5`; the last of `as_int` and `as_double` sent wins); `Count` (decimal text), `Sum`, `Minimum`,
   `Maximum`, `BucketCounts` and `ExplicitBounds` for the histogram types. A member that does not apply to the type is empty text
   or an empty list. `Count` of a histogram, exponential histogram or summary is `0` when not sent (proto3's default); `Sum` is
   empty when a histogram or exponential histogram did not send the optional `sum`, and `0` for a summary (its `sum` is not
   optional); `Minimum` and `Maximum` are empty when not sent, and an exponential histogram's are dropped with its other
   members (decision 5 keeps its count and sum only). Doubles are written as their shortest round-trip text, with `NaN`,
   `Infinity` and `-Infinity` as such (the JSON mapping spells them as those strings). Bucket counts and bounds arrive packed or
   unpacked and are read either way.
5. **Metrics: `AggregationTemporality` and `IsMonotonic`.** Decision 5 names them for a sum. The histogram and exponential
   histogram messages carry the same enum, so it is kept for those three types (`unspecified`, `delta` or `cumulative`, the
   proto's default `unspecified` when not sent) and is empty for a gauge, a summary and a metric with no data. `IsMonotonic` is
   false for every type but a sum. The field only deepens decision 5; nothing it fixes is removed.
6. **Dropped members are still checked.** Exemplars, `flags`, an exponential histogram's `scale`, `zero_count`,
   `zero_threshold`, `positive` and `negative` buckets, and a summary's quantile values are read for their wire type or JSON
   kind, range, and (for exemplars) their span id (8 bytes) and trace id (16 bytes, either may be empty), and then discarded.
   A bad one makes the export malformed, so a protobuf export and a JSON export of the same bad data fail alike. Their
   `sint32` fields are checked as varints and as JSON integers; their value is not decoded.
7. **Enums stay strict.** `aggregation_temporality` above 2 and a `severity_number` above 24 are `NumberOutOfRange`; a JSON enum
   given as a name is `EnumNotInteger`. No new `OtlpMalformed` member is needed, so `OtlpStatusWriter` has nothing to add.
8. **Logs.** A log record keeps time and observed time (decimal text, `0` when not sent), `SeverityNumber` (0 to 24),
   `SeverityText`, the body, attributes, the dropped-attribute count, `Flags`, trace id and span id (lowercase hex, empty when
   not sent: unlike a span's, a log record's ids may be absent), and `EventName`. The body is a string body as itself, no body
   as empty text, and any other `AnyValue` as its OTLP JSON mapping text (`{"intValue":"7"}`, `{"doubleValue":0.5}`,
   `{"arrayValue":{"values":[...]}}`: 64-bit integers as strings, bytes as base64, no extra whitespace), written with
   `Utf8JsonWriter`; `BodyType` also carries the body's type name so a test can tell a string body from a JSON-looking one.
9. **Result shapes.** `OtlpMetricDecoder` and `OtlpLogDecoder` have `DecodeProtobuf` and `DecodeJson` like the trace decoder and
   return `OtlpMetricDecodeResult` and `OtlpLogDecodeResult` (the records, or the named `OtlpMalformed`; no exception leaves a
   public method). The three signals share the protobuf reader, the JSON readers, the resource and scope builders and the
   response and status writers; they differ only in their field tables.