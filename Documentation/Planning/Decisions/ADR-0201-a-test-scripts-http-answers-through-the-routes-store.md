# ADR-0201 — A test scripts HTTP answers through the `routes` store

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2539, from the
  stand-in fitness audit's gap G1 (the REST and webhook fake). Builds on the stand-in principles of 2026-11-05
  ("Controllable", "Composable", "Configuration as data") and secure by default.
- **Builds on:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 3 to 5,
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (stores and their generic
  operations).

## Context

Read from source on 2026-12-10:

- `Surl.Api`'s response override hook (`ResponseOverrideHook`, `SurlServerFaults.AddOverride`, ADR-0124 decision 5) is
  asked at fault points and answers a `SurlFault`, which `ToRule` turns into a fault rule through `--fault`'s own reader.
  It can therefore choose only what a fault rule can: an error status (`Reply`, an optional `body=` text), a delay, a drop.
  It is a .NET callback, so `surl`, the control endpoint and `surl-mcp` cannot reach it. The point it is asked at for HTTP
  is the command stage, which `HttpRequestAnswerer.AnswerChosenErrorAsync` asks after the login and before the content store,
  for every method, so an override can make a `POST` answer a chosen status, but with no body of its own, no header and no
  success shape beyond what a fault `error` rule writes (ADR-0186's text for the status).
- `HttpRequestAnswerer` answers `GET` and `HEAD` from the content store, `PUT` only under `--allow-uploads`, and every other
  method (`POST`, `PATCH`, `DELETE`, `OPTIONS`, `TRACE`, `CONNECT`) `405` with `Allow`, or `501` for an unknown one.
- The recording (`SurlServer.Exchanges`, `RecordExchanges`) holds wire bytes, so a request body is readable from it only with
  recording on; no host reads a request body back as data.
- Stores (ADR-0200) are reached by every host through generic operations: `--seed store:operation`, `Surl.Api`'s
  `RunStoreOperationAsync`, the control endpoint's store routes and `surl-mcp`'s `run_store_operation`; reset, snapshot and
  restore of a chosen store are generic too.

## Decision

1. **The scripted answers are a store, `routes`, not the hook made data.** A new built-in store, named `routes`
   (not one of `StoreKind`'s thirteen, which stay frozen), is held by an instance that serves an `http` or `https` listen
   URL. Being a store, it is seedable at start, resettable between tests, snapshottable and restorable, observable, and
   reached by every host with no new option and no new host code. The hook stays what it is.
2. **Operations.** `add_route` (seed), `list_routes` (list), `read_requests` (read). `add_route` takes `method` and
   `path` (required), `status` (200 to 599, default 200), `body` (UTF-8 text), `content_type`, `headers` (one
   `Name: value` per line), `times` and `keep_on_reset`. A route the store cannot hold (a bad method or path, a status outside
   200 to 599, a body for 204, 205 or 304, a reserved or malformed header, a body past 1 MiB, more than 1000 routes) is the
   store's own refusal, with the text of the cause. The configuration only grows: later operations and arguments are added,
   none repurposed.
3. **Matching.** Routes are tried in the order added; the first whose method matches (a method token, or `*` for all; a `GET`
   route also answers `HEAD`) and whose path pattern matches (the request path without its query; literal text in which `*`
   matches any run of characters, `/` included) and which has answers left (`times`) answers. A request no route matches is
   answered exactly as before.
4. **Precedence.** After the login (a scripted answer is never given to a client the policy refuses), after a fault rule's
   chosen error and the other command-stage faults (faults win over scripts), after the upload limit, and before the
   content store and method dispatch (a `GET` route replaces a file; a `POST`, `PATCH`, `DELETE`, `OPTIONS`, `TRACE` or `PUT`
   route replaces the `405` or the upload). The content store answers when no script matches. A login that binds the body (a
   Digest `auth-int`-like check) reads the body first, so its scripted request is recorded with an empty body.
5. **Off unless asked.** With no route the store is empty and every answer is as it always was; nothing is added to any
   existing option's behaviour. Writes still need a login unless `--allow-anonymous`, as for every answer.
6. **Reading back.** Each request a route answered is kept (route ID, method, target, header fields, body up to 1 MiB with a
   truncated flag, the 1000 newest) and `read_requests` returns them oldest first. The values of `Authorization` and
   `Proxy-Authorization` are replaced by `redacted`, as the exchange log does (ADR-0182). Only requests a route answered are
   kept; the recording stays the record of every exchange.
7. **Events, reset, snapshot.** An `add_route` publishes a `StoreChangedEvent` (`routes`, `Seeded`, the route ID, the body's
   size); reset (`Reset`) drops every route not seeded with `keep_on_reset` (kept ones get their `times` back) and every
   recorded request; snapshot and restore (`Restored`) take and put back routes, what is left of their counts and the
   requests, its size the sum of their bodies.
8. **Every HTTP version.** The one `ScriptedHttpResponses` of the instance is given to the HTTP/1.x and HTTP/2 server (`http`,
   `https`, `h2c`) and to the HTTP/3 server, so the same routes answer on each.
9. **Where it lives.** `ScriptedHttpResponses`, `ScriptedHttpRoute` and `ScriptedHttpRequest` are in
   `Surl.Protocol.Http.UnitLibrary` (the book, thread-safe, with no store concept); `ScriptedResponseStoreRegistration` in
   `Surl.Composition` joins it to the registry and describes the operations as data; `HttpRequestAnswerer` asks it.

## Consequences

- Not built in this decision, to be filed when asked for: binary bodies (`body_bytes`), response delays and sequences beyond
  `times`, matching on header or body, templated bodies, removing a single route (reset is by store).
- A test that wants a different answer per call adds routes with `times`, which are matched in order.
- `Surl.Api` gains no typed member; it reaches the store through `RunStoreOperationAsync` and `DescribeStores`.

## Amendment 2026-12-11 (BL-2609): a route answers exact bytes, and `Surl.Api` and `surl-mcp` seed routes at start

- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, from the Surly book's
  request list, item 2 (GraphQL, JSON-RPC, Connect RPC and OTLP recipes and their agent twins).
- **Oracle:** upstream curl 8.21.0, pinned in `UpstreamCurlBuilds.json`. Its `-d`, `--data-binary`, `--json` and `-H`
  make every POST these recipes need; BL-2615 records them with `Record-CurlExchange.ps1` and asserts the scripted
  answer against it. No byte is pinned in this amendment, so none was measured here.

Read from source on 2026-12-11: in a `--seed` item a `Bytes` argument is the UTF-8 of its text
(`StoreArgumentValues.Parse`), while in the control endpoint's and `run_store_operation`'s JSON it is base64. A seed item
is at most `ConfigurationItemReader.MaxItemLength` (4096) characters, and `;`, `=` and `%` in a field are percent-encoded.
`SurlServerOptions` has no seed member, and `start_server` has `cookies`, `redis_keys`, `directory_ldif` and `dns_zones`
beside `arguments`.

1. **`body_base64`, a Text argument holding base64.** `add_route` gains `body_base64`, optional: the body as standard
   Base64 (RFC 4648 section 4, with padding, no line breaks), decoded by the store. It is declared `StoreArgumentType.Text`,
   not `Bytes`, so the one argument means the same on every host. Declared `Bytes`, it would be base64 over the control
   endpoint and `run_store_operation` and the UTF-8 of its text in a `--seed` item. (This replaces the
   `StoreArgumentType.Bytes` the task BL-2609 first named.) `body` is not repurposed: it stays UTF-8 text.
2. **Refusals.** `body` and `body_base64` together, base64 that does not decode, and a decoded body past the unchanged
   1 MiB limit are each the store's own refusal, naming the argument (`body_base64`) and never its value. A body for 204,
   205 or 304 is refused as for `body`. The length is checked before the bytes are allocated. An empty `body_base64` is an
   empty body, as an empty `body` is.
3. **Content type.** With `body_base64` and no `content_type`, the route answers `application/octet-stream`, not the
   `text/plain; charset=utf-8` that `body` defaults to (binary bytes are not text). With `body` it is as before. A given
   `content_type` is always sent as it is.
4. **Size in a seed item.** A `--seed` item stays at 4096 characters, so a `body_base64` seed carries about 3 KiB of bytes
   (the 4096-character limit of the whole item, less its other words). That limit is not raised: it guards every
   seed. A larger body is added after start (`RunStoreOperationAsync`, `run_store_operation`, the control endpoint), which
   take up to the 1 MiB limit.
5. **`body_file` is not added.** A route body read from a local file would take a path, and a path inside a `--seed` item
   is read by the store, outside `PathConfinement` and `CommandLinePathMembers` (which confine the `SurlCommandLine`
   members `surl-mcp` knows hold paths). The generic seed path reads no local path (`SeededContent`: "No local path is
   ever read"), and this would be the first store argument to break that. `body_base64` serves the same need with no
   file: a test reads its fixture itself and encodes it. A later `body_file` needs its own decision that routes it
   through `PathConfinement`.
6. **`SurlServerOptions.Seeds`.** An `IList<string>`, each item one `--seed` value in `surl`'s own grammar
   (`<store>:<operation>[;<argument>=<value>]...`), generic over every store's seed operations. `SurlServerArguments.Compose`
   writes each as `--seed <item>`, once per item in order, after `--set-cookie` (`Cookies`) and before `--log-level`;
   `ConfigFiles` and `AdditionalArguments` still follow, so a `--seed` in `AdditionalArguments` is applied after the typed
   ones. A null item is an `ArgumentException` (`ThrowIfMisused`); every other refusal is `surl`'s, at parse (exit 2,
   `surl: option --seed: <reason>`) or at start (`surl: --seed <store>:<operation>: <reason>`), thrown as
   `SurlServerStartException`. The seeds are the `--seed` seeds of `surl` and behave as they do there: applied before any
   listener binds, nothing applied if any fails, and gone after `ResetAsync` unless they carry `keep_on_reset`.
   `Application/Surl.Api/CLAUDE.md`'s sentence "There is no `--seed` equivalent in `SurlServerOptions`" is replaced.
7. **`start_server`'s `seeds`.** An array of strings, `maxItems` 64 (as `cookies`), each one `--seed` item as in decision
   6, passed to `SurlServerOptions.Seeds` in order. It sits in the input schema beside `cookies` and the start-time seeds
   (`redis_keys`, `directory_ldif`, `dns_zones`), read by `StartTimeSeedArguments`. `--seed` words in `arguments` keep
   working and apply after `seeds`. A seed the store refuses is `isError` with `surl`'s text (the item's text, never
   more than the refusal names), leaves nothing running and uses no `MaxServers` slot. No path member is added, so
   `PathConfinement` has nothing new to confine.
8. **RateLimit quota with routes as they stand.** `times` is a count of answers, matched in order: a route
   `method=GET;path=/api/*;status=200;headers=RateLimit: limit=2, remaining=1, reset=30%0ARateLimit-Policy: 2%3Bw=30;times=2`
   answers the first two requests, then a second route `method=GET;path=/api/*;status=429;headers=RateLimit: limit=2,
   remaining=0, reset=30%0ARateLimit-Policy: 2%3Bw=30%0ARetry-After: 30` (a `Retry-After` is a plain `Name: value` line) answers every
   request after it. Percent-encoding is needed inside a `--seed` item for the line feed (`%0A`) and for each `;` in a field value (`%3B`). Add `keep_on_reset`
   to both to have a reset restore the count. No new mechanism is needed for the quota.
9. **OTLP's `200`.** Until the OTLP receiver of ADR-0212 lands, the OTLP recipes' `200` is a route
   (`method=POST;path=/v1/traces;status=200`, and `/v1/metrics`, `/v1/logs`), whose `read_requests` shows the exported
   body. The receiver replaces it, and the route form stays valid.

The configuration only grows: `body_base64`, `Seeds` and `seeds` are additions, no existing argument, property or field is
repurposed, and with none given every answer is as before.

## Amendment 2026-12-12 (BL-2825): a route names its interim (1xx) responses with `interim`

- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12, from the stand-in need to
  test a client that handles `103 Early Hints` or the resumable-upload `104`.
- **Oracle:** the specifications: RFC 9110 section 15.2 (1xx), RFC 9113 sections 8.1 and 8.2.2, RFC 9114 section 4.1 and
  RFC 8297. No byte is pinned here, so nothing was measured and no upstream curl source is cited; BL-2824 (HTTP/1.1) and
  BL-2829 (HTTP/1.1, HTTP/2, HTTP/3) measure pinned upstream curl 8.21.0, never the Curl port (ADR-0003).

Read from source on 2026-12-12: `HttpAnswer.InterimResponses` (`HttpInterimResponse(HttpStatus, fields)`) is written before
the final head by `Http1AnswerWriter` (none to an HTTP/1.0 request, RFC 9110 section 15.2), `Http2StreamAnswerWriter` (a
`HEADERS` frame without `END_STREAM`, RFC 9113 section 8.1) and `Http3StreamAnswerWriter` (RFC 9114 section 4.1). Nothing
outside tests sets it. `ScriptedHttpResponses` reserves `content-length`, `transfer-encoding`, `connection` and
`content-type` for `headers`.

1. **The argument.** `add_route` gains `interim`, optional, `StoreArgumentType.Text`, after `keep_on_reset`. The same text
   means the same on every host (as `body_base64`, amendment BL-2609 point 1). `headers`, `body` and the rest are not
   repurposed, and a route without `interim` is answered as before.
2. **Grammar.** `interim` is a list of interim responses, in the order sent. A response is a block of lines: the first
   line is the status (three digits, 100 to 199); each further line is one `Name: value` field, in the grammar and with the
   whitespace trimming of `headers`. A blank line ends a block and starts the next. A trailing line feed and `\r\n` line
   ends are tolerated. In JSON (control endpoint, `run_store_operation`, `Surl.Api`) it is one string with `\n` and `\n\n`.
   In a `--seed` item the line feed is `%0A`, a blank line `%0A%0A`, and `;`, `=` and `%` in a field are `%3B`, `%3D` and
   `%25` (amendment BL-2609's rule), so a `103` with a `Link` then a `104` is
   `interim=103%0ALink: </style.css>%3B rel%3Dpreload%0A%0A104%0AUpload-Draft-Interop-Version: 6`. The 4096-character
   `--seed` item limit stands.
3. **Statuses.** Allowed: `100`, `102`, `103`, `104` and every other 1xx value except 101. `101 Switching Protocols` is
   refused: it hands the connection to another protocol and is not interim (RFC 9110 section 15.2.2; `HttpInterimResponse`
   says the same). `100` is allowed although no `Expect: 100-continue` was sent, because a client must accept an
   unsolicited 1xx (RFC 9110 section 15.2); a test of that client needs it.
4. **Limits.** At most 8 responses per route and 16 fields per response, and at most 8192 characters in the argument. More
   is the store's refusal.
5. **Refused fields.** A stricter rule than `headers`, because a 1xx has no payload and no framing: `Content-Length`,
   `Content-Type`, `Content-Encoding`, `Content-Range`, `Trailer`, and the connection-specific `Connection`, `Keep-Alive`,
   `Proxy-Connection`, `Transfer-Encoding`, `TE` and `Upgrade` (RFC 9110 section 15.2; RFC 9113 section 8.2.2; RFC 9114
   section 4.2). A field with a bad name or a value holding a CR, LF or NUL is refused as in `headers`. `Link` (RFC 8297),
   `Upload-*`, `Location`, `Retry-After` and the like are allowed. A refusal names the argument and the field name or the
   position, never a field value.
6. **Other refusals.** A status line that is not three digits, a status outside 100 to 199, a block with no status, and too
   many responses, fields or characters are each the store's own refusal naming `interim`. An empty `interim` is the same as
   none, as an empty `body` is not an error.
7. **Per version.** Every request the route answers gets the responses in order before its final answer, on HTTP/1.1,
   HTTP/2 and HTTP/3; names are lowercase on the latter two (RFC 9113 section 8.2.1, RFC 9114 section 4.2). An HTTP/1.0
   request gets none (RFC 9110 section 15.2), as `Http1AnswerWriter` already does. A `HEAD` that a `GET` route answers gets
   them too. `times` counts a route's final answers, so a route answering twice sends its interim responses twice.
8. **Precedence and faults.** Unchanged (decision 4): a fault answers instead of a route and so sends no interim response
   from it; the login and the upload limit come first.
9. **Showing and events.** `list_routes` shows `interim` as the argument text in the grammar above, normalised (one line
   feed between fields, a blank line between responses, the status without padding), so a listed route can be added again.
   `read_requests` is unchanged. No new event kind is added and the `StoreChangedEvent` of an add is unchanged (`routes`,
   `Seeded`, the route ID, the body's size): interim responses are part of the route, not of its body. The recording holds
   the bytes sent.
10. **Stand-in.** `interim` belongs to the existing `routes` store, so seed, reset (`keep_on_reset`), snapshot and
    restore carry it as decision 7 says, with no new mechanism. It composes with `times` for a client that sees a `103` on
    the first request only.
11. **`--aihelp http`** (BL-2828) adds `interim` to the `add_route` argument list: interim responses sent before the answer,
    each a status 100 to 199 except 101 then `Name: value` lines, a blank line between responses (in a `--seed` item `%0A`
    and `%0A%0A`); at most 8 responses of 16 fields; none to an HTTP/1.0 request. It adds one example, a `GET` route with a
    `103` carrying a `Link` field, then `curl -sS -i`.

Build tasks, filed on 2026-12-11 and unchanged in scope, each with a Log line from this decision:

- **BL-2826**, the route book in `Surl.Protocol.Http`: `ScriptedHttpRoute` holds the parsed responses (none by default),
  `ScriptedHttpResponses` refuses per points 3 to 6, `HttpRequestAnswerer` sets `InterimResponses`. Tests: one, several,
  each refusal, no interim response when a fault answers, snapshot and restore keep them.
- **BL-2827**, the `add_route` argument: parsing point 2 in the store, the same route from a `--seed` text and a JSON value,
  `list_routes` per point 9, refusals that never echo a value, no event change.
- **BL-2828**, `--aihelp`: point 11, with the example run by `CommandLineRunnerAiHelpTests`.
- **BL-2829**, the measurement: pinned upstream curl 8.21.0 on HTTP/1.1, HTTP/2 and HTTP/3 against a live `surl` with the
  `104` case and the `103` then `104` case; a writer is fixed only if curl shows it wrong.

No further task is needed. The configuration only grows: `interim` is an addition, no argument is repurposed, and with it
absent every answer is as before.
