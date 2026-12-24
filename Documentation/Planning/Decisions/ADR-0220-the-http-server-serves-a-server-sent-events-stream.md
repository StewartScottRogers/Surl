# ADR-0220 — The HTTP server serves a Server-Sent Events stream: `--sse`, the `sse` store, resume by `Last-Event-ID`

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2715, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 12,
  recipe `sse-read-a-server-sent-events-stream` and its C# and agent twins).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles, faults),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store is an `ISurlStore`),
  [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) and its 2026-12-11 amendment (routes, `Seeds`),
  [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) (`--add-header`),
  [ADR-0212](ADR-0212-the-otlp-http-receiver.md) and [ADR-0213](ADR-0213-the-webdav-server.md) (the model for shape).
- **Amends:** nothing. ADR-0002 decision 3's table is not changed: decision 1 puts the code in an existing library, where
  ADR-0210 decision 3 had planned a `Surl.ServerSentEvents`.
- **Acted on by:** BL-2716 (event file and stream text), BL-2717 (answering a stream path), BL-2718 (`--sse`), BL-2719 (the
  `sse` store), BL-2720 (`Surl.Api`, `surl-mcp`), BL-2721 (`--aihelp`), BL-2722 (upstream curl pin), and the tasks this ADR
  files (decision 11).
- **Oracle:** the specification, WHATWG HTML Living Standard section 9.2, "Server-sent events" (9.2.2 the `EventSource`
  reconnection and `Last-Event-ID`, 9.2.3 processing model: `200` with `text/event-stream` only, `204` stops reconnecting,
  9.2.4 the `text/event-stream` MIME type, 9.2.5 the stream format, 9.2.6 interpreting an event stream, 9.2.7 authoring notes).
  Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read
  2026-12-11) has no `--sse`; the option is the Curl port's and is named in prose only. Upstream curl reads a stream as a
  plain body with `-N` and sends `Last-Event-ID` with `-H`. **Measured on 2026-12-11** with `Record-CurlExchange.ps1` against
  that build, this ADR's only pinned bytes:
  - `curl -sS -N http://127.0.0.1:<port>/events` sends `GET /events HTTP/1.1`, `Host: 127.0.0.1:<port>`,
    `User-Agent: curl/8.21.0`, `Accept: */*`, and nothing else (`-N` changes no byte on the wire);
  - adding `-H "Last-Event-ID: 2"` adds exactly one line, `Last-Event-ID: 2`, after `Accept: */*`;
  - a canned `200` with `Content-Type: text/event-stream` and `Transfer-Encoding: chunked`, whose chunk boundary falls in the
    middle of an event, prints the stream byte for byte (`id: 1\ndata: one\n\nid: 2\ndata: two\n\n`) and exits 0;
  - a canned `204 No Content` with `Connection: close` prints nothing and exits 0.

  The Curl port is not evidence.

## Context

Read from source on 2026-12-11:

- `HttpAnswerBody.Streamed` (`Surl.HttpServing`) is a body written while it is produced: over HTTP/1.1 each piece is one
  chunk (RFC 9112 section 7.1), over HTTP/1.0 the connection's close ends it. Only the HTTP/1.x writer
  (`Http1AnswerWriter`) sends one. `Http2StreamAnswerWriter` and `Http3StreamAnswerWriter` know `Bytes`, `ContentFile` and
  `ContentFileParts` and take the body's length first, so neither can send a body whose length is not known. The one
  `HttpAnswerBody.Streamed` today is the extended MCP and SignalR servers' own event streams.
- `HttpRequestAnswerer` decides every answer for HTTP/1.x, HTTP/2 and HTTP/3 (ADR-0081 decision 8): login, fault rule and
  upload limit, routes, then the content store. A file of event text served from the store comes as `text/plain` and
  `get_exchanges` shows one exchange (the report's repro).
- `FaultRule.AfterBytes` with `FaultKind.Drop` cuts a connection after that many bytes were sent on it; a rule scopes by
  `path` and `command` (ADR-0124 decision 4, ADR-0188). A delay or drop at the command stage acts before the answer's head.
- `StoreChangedEvent` takes any `StoreName`, a custom change name, a `Name` (the path) and a `ByteCount`. `ISurlStore` is
  the open extension point (ADR-0200).
- `IIdentifierRandom` and `TimeProvider` are injected everywhere; no code `Sleep`s.

## Decision

### 1. Placement (kind A, no new library)

The stream code goes in `Surl.Protocol.Http.UnitLibrary`, as BL-2716 and BL-2717 say: `ServerSentEventStreams` (the instance's
book of streams, thread-safe, no store concept, as `ScriptedHttpResponses` is), `ServerSentEventFile` (parser and serializer),
`ServerSentEvent`, and `HttpRequestAnswerer`'s `AnswerServerSentEventsAsync`. A horizontal library is for a piece two
servers share (ADR-0210 decision 3), and none does: the extended SignalR and MCP servers have their own writers over
`HttpAnswerBody.Streamed` and never read an event file. `Surl.ServerSentEvents` is therefore not created and ADR-0002 is not
amended. `ServerSentEventStoreRegistration` is in `Surl.Composition.Stores` (decision 7). Kind A: `SURL_EXTENSIONS=0` does not
turn it off (ADR-0210 decision 4).

### 2. The event file and the text of a stream (BL-2716)

The event file is the event stream's own text (WHATWG 9.2.5), UTF-8, up to 1 MiB, read once at start. A byte order mark at the
start is removed (9.2.6). Lines end in CRLF, LF or CR. The blocks are those lines between blank lines, read by 9.2.6's rules:
- a line starting `:` is a comment; a line with no `:` is a field name with an empty value; one space after the first `:` is
  dropped; `id`, `event`, `data` and `retry` are the fields kept, and any other field is ignored, as 9.2.6 says;
- a block with a `data` line is an **event**: its `data` lines joined with LF, its `event` type (default `message`), its `id`
  (an `id` holding U+0000 is ignored, as 9.2.6 says; an empty `id:` is kept, because it resets the client's last event ID);
- a block with no `data` line is not an event. Its comment lines become a **comment item** (a keep-alive text a test wrote on
  purpose), its `id` and `event` are dropped, and its `retry` is read as below.

`retry` is digits only (else the file is refused) and 0 to 3,600,000 ms. The **last** `retry` in the file is the stream's
`retry_ms` unless the store operation gives one (an argument wins over the file). It is not kept in place: it is written once,
as `retry: <ms>` and a blank line, at the head of **every** response of the stream, a resumed one included, so a client
that reconnects is told again (9.2.2 sets the reconnection time from the stream the client last read).

**The last block must end in a blank line** (a final line ending alone is not enough). 9.2.6 discards a block still pending at
the end of the file, which would silently drop the last event a test wrote, so the file is refused instead, naming the line
(`the last event is not followed by a blank line`). Also refused: a file past 1 MiB, more than 10,000 events and comment items
in one stream, a `data` of more than 64 KiB in one event, and any `retry` that is not digits or is out of range. A refusal
names the cause and never the file's text (NFR-019 does not apply to a start-up text, but a seed never echoes a value).

**Serialized form**, written by the server whatever line endings the file had, UTF-8, LF only: an event is
`id: <id>\n` (only if it has one), `event: <type>\n` (only if given and not `message`), one `data: <line>\n` per line of data
(`data:` with no space for an empty line), then `\n`. A comment item is `: <line>\n` per line, then `\n`. So the same
file read and written twice is the same bytes (BL-2716's byte-for-byte test). Events keep their order. An event with no `id`
is sent without one: it can never be resumed from.

### 3. How a stream path is answered (BL-2717)

The place in `HttpRequestAnswerer`: login, fault rule and upload limit, routes, **event streams**, then the content store.
A route for the path therefore overrides a stream (as it does a file), and a stream replaces a file of the same path.

- **Match.** The request path as sent, without its query, equal to a stream's path (no `*`: a stream is one named resource).
  A path with `=`, `;` or space in it is written percent-encoded in the option.
- **`GET`:** `200`, `Content-Type: text/event-stream` (no `charset` parameter: 9.2.4 fixes UTF-8), `Cache-Control: no-store`,
  `Date`, `Server`, no `Content-Length` and no `Content-Encoding` (the stream is never compressed, whatever `Accept-Encoding`
  says: compression would buffer events), then the body of decision 5 as an `HttpAnswerBody.Streamed`. Fields from
  `--add-header` (so `Access-Control-Allow-Origin` for a browser test) and `--set-cookie` are added as for every answer.
  **`HEAD`:** the same head, no body, no reader.
- **Other methods.** `POST`, `OPTIONS` and the rest are `405` with an `Allow` of `GET, HEAD`; nothing else about them changes.
- **Reads need what `GET` needs:** the login rule of FR-014. A share's access and the dot-file rule do not apply, because a
  stream is not a file.
- **HTTP versions:** HTTP/1.1 (chunked), HTTP/1.0 (close-delimited), HTTP/2 over `https` and `h2c`, and HTTP/3, all from the same
  answer (decision 8 of ADR-0081). Each event is one piece, flushed when written: one chunk on HTTP/1.1, one `DATA` frame
  on HTTP/2 and HTTP/3. HTTP/2 and HTTP/3 cannot send a `Streamed` body today (Context); decision 11 files the task that
  teaches both writers, and BL-2717 waits for it.
- **Limits** (ADR-0006): at most 64 streams, 10,000 events a stream, 256 readers waiting at once in an instance. A reader past
  256 is answered `503` with the ADR-0186 text and `Retry-After: 1`, before any stream byte is written.

### 4. Hold open or close

A stream is **finite** (the default) or **open**:
- **Finite.** A response sends the `retry` head, then every event after the resume point, then ends the response cleanly (the
  last chunk, or `END_STREAM`). The stream keeps its events, so a reconnect with `Last-Event-ID` resumes (decision 5).
  `--sse` makes finite streams.
- **Open** (`add_stream` with `open=true`). After the events, the response stays open and writes each event `add_event`
  appends, on cue, until `end_stream`, the client leaves (the exchange's cancellation, never a poll), a reset, or a fault. An
  open stream is how a test sends an event "now" and asserts the client saw it.

`end_stream` makes the stream **ended**: readers waiting on it are finished cleanly, and every later request for it is `204`,
whatever it sends (decision 6).

### 5. `Last-Event-ID`: resume after it

The request's `Last-Event-ID` field (one value; a second field, a value of more than 1,024 characters or holding NUL, CR or LF
is treated as no field, as 9.2.2 never produces one) is looked up among the stream's events' `id`s:
- **Known:** the response resumes **after the last event** with that `id` (the newest, if an `id` repeats), the comment items
  after it kept. The `retry` head is still written first.
- **Unknown, or empty, or absent:** the response restarts from the first item. (This is also what a client gets that never
  read the stream: a reconnect to a server that restarted. A test that wants a refusal uses `error;reply=...`.)
- **Known and last:** nothing is left to send. A finite stream answers `204` (decision 6). An open stream answers `200` and
  waits for the next `add_event`.

No per-client cursor is kept: the answer is a function of the stream's items and the request, so a test gets the same
bytes every run. Events added by `add_event` get no `id` unless the test gives one (a stand-in must not invent what a test
asserts on); `list_streams` shows the ids.

### 6. `204` and when it is sent

A request is answered `204 No Content` (WHATWG 9.2.3: a client stops reconnecting), with `Date` and `Server` and no
`Content-Type`, when:
1. the stream is **ended** (`end_stream`), whatever `Last-Event-ID` says; or
2. the stream is **finite**, and nothing follows the resume point (the client has the last event: a finite stream is "used
   up" for it). A finite stream with no events at all is `204` too.

A request with no `Last-Event-ID` for a finite stream with events is `200` every time, so reading it again from scratch always
works.

### 7. The `sse` store (stand-in answers 1 to 3)

A new in-memory `sse` store (ADR-0200) on `Surl.Composition.Stores` (`ServerSentEventStoreRegistration`; `Application/Surl.Composition.UnitLibrary/CLAUDE.md`
lists it), held by an instance that serves an `http` or `https` listen URL, always present there and empty until a stream
is added. It is held in memory even with `--directory`. Operations, data served by every host's generic
`list_store_operations` and `run_store_operation`, by the control endpoint's store routes and by `--seed`:
- `add_stream` (seed): `path` (required), `text` (event-stream text, decision 2's rules), `text_base64` (the same as base64,
  as ADR-0201's amendment; both together is a refusal), `open` (default false), `retry_ms`, `keepalive_ms` (0 for none; 100 to
  3,600,000: an open stream writes the comment `: keep-alive` and a blank line when that long passes on the injected clock
  with nothing written), `pace_ms` (0 to 60,000, default 0: a response waits that long on the clock between events it
  replays, so a test under a fake clock drives it by advancing time), `keep_on_reset`. A path already present, past 64
  streams, or a bad argument is the store's own refusal naming the argument. With no `text`, the stream is empty:
  a finite empty stream is `204`, an open one waits. **A stream needs no file**, so a test builds one entirely from
  `--seed sse:add_stream;path=/events;open=true`.
- `add_event`: `path`, `data` (required, may hold LF for several `data` lines), `id`, `event`, `comment` (adds a comment
  item instead; with `data` it is a refusal). The event is appended and every reader waiting on the stream is handed it.
- `end_stream`: `path`.
- `list_streams` (list): per stream `path`, `event_count`, `open`, `ended`, `retry_ms`, `readers`, and the ids in order.
- `read_connections` (read): each response the server began for a stream, oldest first, the 1,000 newest: `path`,
  `last_event_id` (the field as received, or null), `resumed` (`fresh`, `after-event` or `restarted`),
  `first_event_index`, `events_sent`, `bytes_sent`, `state` (`open`, `finished`, `ended`, `dropped`). The values of fields other than
  `Last-Event-ID` are not kept; this is how a test sees what the client sent and what the server sent, because the exchange
  recording of an open stream is published only when the response ends.

Reads publish nothing and consult no fault (ADR-0164). **Reset** (`Reset`) removes every stream not seeded with
`keep_on_reset`, and returns a kept one to its start state (its first events only, not ended), finishing its readers cleanly,
and drops `read_connections`. **Snapshot and restore** (`Restored`) take and put back the streams with their events (added
ones included), `open`, `ended` and the settings, not the readers (a restore finishes them cleanly), its size the sum of
the events' bytes.

### 8. Events (stand-in answer 2)

Every change is a `StoreChangedEvent` of store `sse`, `Name` the stream's path, `ByteCount` the bytes the change carries, and a
change name of the store's own:
- `Seeded` (`add_stream`), `EventAdded` (`add_event`, the event's bytes), `Ended` (`end_stream`), `Reset`, `Restored`;
- `Connected` (a response began with no usable `Last-Event-ID`), `Resumed` (a known `Last-Event-ID`) and `Restarted` (an
  unknown one), `Name` the path, so a test counts reconnections by counting `Resumed` and `Restarted` (the "each reconnect"
  the book wants); they match `read_connections`' `fresh`, `after-event` and `restarted`;
- `EventSent`: one event or comment item was written to a reader, `ByteCount` its serialized bytes (the head's `retry`
  block included in the first one). It is published when the bytes were handed to the connection, so a cut by a fault
  after-bytes rule publishes only the pieces that were written whole.

The exchange itself is the usual HTTP exchange event, published when the response ends or the connection drops, with
`ExchangeId` on every event above except a seed, reset or restore. No new event type is needed.

### 9. Faults (stand-in answer 4)

Per listener, path or account, as for every answer:
- `drop;after-bytes=<n>` scoped `path=/events` cuts a connection after `<n>` bytes of the response, the head's bytes included,
  in the middle of a chunk or a frame as it falls. That is the mid-stream fault: the client reconnects with the `Last-Event-ID`
  of the last event it read whole. `times=1` stops the second response from being cut. The state of the response in
  `read_connections` is `dropped`.
- `delay` (command stage) delays the head before `200`; `error;reply=<status>` answers a chosen error before any byte of
  the stream (an `EventSource` fails on a non-`200`, and `204` stops it); `refuse-login` answers `401`.
- **Not applicable:** a delay between events by a fault (use `pace_ms`, or `add_event` on cue); `out-of-space` (nothing is
  stored). No new fault kind.

### 10. Time and randomness (stand-in answer 5)

Waiting for an event, `pace_ms` and `keepalive_ms` use the injected `TimeProvider` (a timer on it, never `Thread.Sleep`
or `Task.Delay` with the system clock) and the exchange's cancellation, so a test with a fake clock advances time to send
a keep-alive. No random number is used (`id`s are the test's), so `--random-seed` has no effect on a stream.

### 11. The option, the three hosts, `--aihelp`

- **Option.** `--sse <path>=<file>`, repeatable (at most 64, past it exit 2), in the categories `http`, `testing`, and a `-K`
  file line `sse` (`sse = "/events=events.txt"`). The value is split at its first `=`; left, the path (decision 3; must start
  with `/`, no `*`, `?`, `#`, space or control character, not repeated); right, a local file read at start by
  `ReadStartFile` (so its path is classified in `CommandLinePathMembers`, and `surl-mcp` confines it). The file's text goes
  to `sse:add_stream` (finite, no settings) exactly as decision 2 reads it; **`--sse` has no `retry` argument: `retry:` is a
  line in the file**, so the option has one grammar. A bad value is exit 2, `surl: option --sse: <reason>`, with the reasons
  of decisions 2 and 3, and an unreadable file the start-file reader's text. It takes effect on `http`, `https` and HTTP/3
  listeners; elsewhere it has no effect. Off unless given: with no `--sse` and no `sse` seed every answer is as before.
- **`Surl.Api`.** `SurlServerOptions.EventStreams`, an `IList<SurlEventStream>` (`Path`, `Events` as event-stream text, `Open`,
  `RetryMilliseconds`, `KeepAliveMilliseconds`, `PaceMilliseconds`), added never repurposed, applied as `sse:add_stream`
  before the first listener accepts, nothing applied if any is refused (a `SurlServerStartException` with the store's text).
  BL-2720 chooses whether it composes `--seed` items or applies them in process, because a seed item is at most 4,096
  characters and a stream's text may be 1 MiB; the rule is that the in-process path has no such limit. Events are added later with
  `RunStoreOperationAsync("sse", "add_event", ...)`.
- **`surl-mcp`.** `start_server` gains `event_streams` (an array, at most 16, the same fields, as `redis_keys`), and the
  store's operations are the generic `run_store_operation` and `list_store_operations` ones. `get_exchanges` shows an open
  stream once it ends; `read_connections` shows it while it is open (decision 7).
- **`--aihelp`.** The `http` topic gains the option, the file format (decision 2), `Last-Event-ID`, `204` and the store's
  operations; its example's curl lines are upstream curl's: `curl -N http://127.0.0.1:8080/events` and `-H "Last-Event-ID: 1"`.
  The Curl port's `--sse` is named in prose only (ADR-0210 decision 5).

### 12. Build and the tasks this ADR changes or files

BL-2716 to BL-2722 are the build; their criteria are amended as their `## Log` lines say. One task is filed: **teach the
HTTP/2 and HTTP/3 answer writers to send an `HttpAnswerBody.Streamed` body** (Context), a prerequisite of BL-2717's HTTP/2
and HTTP/3 criterion and of nothing else. The extended MCP and SignalR servers may use it later, which is not planned
here.

## Consequences

- A finite `--sse` stream is a faithful replay: a client that reads all, reconnects with the last `id` and gets `204` stops
  as 9.2.3 says. A test that wants an endless stream seeds `open=true`.
- A keep-alive is never sent unless a test asks (`keepalive_ms`), so a default run writes only what the file holds.
- `Last-Event-ID` is by `id`, not by position, so a file with no `id`s can never resume: every reconnect restarts. That is
  the stream format's rule, not a limitation of the stand-in.
- Not built here, to be filed when asked for: a `Last-Event-ID` query parameter (some polyfills), tailing a changing file,
  per-event delays inside the file, `Content-Encoding`, a CORS shortcut (use `--add-header`), the Curl port's `--sse`.
- The configuration only grows: `--sse`, `EventStreams`, `event_streams` and the `sse` store are additions; with none
  given every answer is as it was.

## Alternatives considered

- **`--sse <path>=<file>[;retry=<ms>]` as the Surly book's `sse-server.py` has it.** A second grammar for what the file can
  say with `retry:`; and `;` is a valid file name character. Refused: the stand-in is no reference, and one grammar serves
  `-K`, seeds and files.
- **A per-client cursor, so a second plain `GET` gets `204` once the stream was read.** Not deterministic across
  reconnects and impossible to reset per test. Refused: `204` is a function of the request and of `end_stream`.
- **Hold every stream open after its events.** An `EventSource` test of a finite stream would then never see its
  connection end, and `curl -N` would never return. Refused as the default; `open=true` is the opt-in.
- **A new `Surl.ServerSentEvents` library (ADR-0210's planning name).** No second server shares it. Refused for now; the
  extended servers' own writers stay.
- **Tolerate a last event with no blank line, as 9.2.6 does.** It silently drops what a test wrote. Refused at start.
- **Invent `id`s for added events.** A test asserts on what it sent. Refused.
- **A mid-stream fault kind of its own.** `drop;after-bytes` already cuts mid-event, and `times` already means once.
  Refused.

## Amendment 1 (2026-12-11, BL-2717): how the cut is made

Decided by Claude under Stewart's delegation.

- **The rule needs `stage=command`.** An `Accept`-stage drop (the default for `drop`) acts before the request's path is known, so
  a rule scoped `path=/events` can match only at the `Command` stage. `drop;after-bytes=<n>;path=/events;stage=command` is
  the mid-stream fault. A drop rule with after-bytes that meets a `GET` of a stream path no longer drops the exchange at
  once: the answer is the `200` and the stream is cut as below. Any other drop is as before.
- **`<n>` counts the bytes of the stream's text, not the head's.** The answerer decides a body and never sees a version's
  framing (ADR-0081 decision 8), so it cannot count the head or a chunk's size lines. The pieces up to `<n>` are written,
  the last one cut short, and the write then fails as on a dropped connection (an `IOException`, so HTTP/1.x aborts the
  connection without the last chunk and HTTP/2 and HTTP/3 reset the stream). A stream shorter than `<n>` is not cut.
- The rule's application is published as a `FaultAppliedEvent` at the cut.

*Amended 2026-12-24 (BL-2988): the same cut now applies to every `http` and `https` response, not only a stream, and
`--fault` accepts the rule ([ADR-0141](ADR-0141-how-a-server-applies-a-command-stage-delay-or-drop.md) amendment 6).*
