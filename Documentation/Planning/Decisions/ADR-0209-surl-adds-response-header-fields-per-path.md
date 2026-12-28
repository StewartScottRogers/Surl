# ADR-0209 — surl adds response header fields per path with `--add-header`

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2616, from the Surly
  book's request list, item 3 (Structured Fields, `RateLimit` and `Content-Digest` recipes and their C# and agent twins).
- **Builds on:** [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles),
  [ADR-0189](ADR-0189-the-http-server-sets-cookies-from-set-cookie-options-and-publishes-the-cookies-curl-sends-back.md) (the model),
  [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) and its 2026-12-11 amendment (routes, `Seeds`).
- **Acted on by:** BL-2617 (HTTP and HTTP/3 servers), BL-2618 (option), BL-2619 (`Surl.Api` and `surl-mcp`), BL-2620
  (`--aihelp`), BL-2621 (pinned upstream curl proof).
- **Oracle:** upstream curl 8.21.0, pinned in `UpstreamCurlBuilds.json`. This ADR pins no byte `surl` sends beyond the
  field lines a test wrote itself, so nothing was measured here; BL-2621 records `curl -i` and `-D` against the result with
  `Record-CurlExchange.ps1`. The Curl port is not evidence.

## Context

Read from source on 2026-12-11:

- Route `headers` (ADR-0201) reach only a scripted answer. `ScriptedHttpResponses` refuses `content-length`,
  `transfer-encoding`, `connection` and `content-type`. A file served from the content store gets no field of a test's
  choosing, so a `Content-Digest` on a served file cannot be set today.
- Cookies are the closest model: `CookieHandler` decorates the `IHttpRequestHandler` and appends `Set-Cookie` fields to
  whatever answer the inner handler gives (files, routes, refusals, `HEAD`, `304`), for the HTTP/1.x and HTTP/2 server and
  for HTTP/3 (`Http3ApplicationProtocol` wraps its answerer in the same handler). It holds a list from the command line
  (`--set-cookie`, at most 64), `SurlServerOptions.Cookies` and `start_server`'s `arguments`.
- `--seed routes:add_route` can script a response, but it answers by method and path with a body of its own; it is the wrong
  tool for "add one field to every answer under `/api/`".

## Decision

1. **A new option, `--add-header <pattern>=<Name>: <value>`, not an extension of the routes store.** Route headers stay what
   ADR-0201 made them: a field of one scripted answer. A field that rides on every answer under a path (a served file, a
   route, a refusal) is a decorator of the answer, as `--set-cookie` is, and it must reach served files, which no route
   replaces. The two compose: an answer from a route carries the route's own fields and then the added ones. No
   argument of `add_route` is added or changed. One configuration model still serves every host (decision 7); the list of
   fields is the same data wherever it is given.
2. **Grammar.** The value is split at its first `=`. Left: the path pattern. Right: one `Name: value` line, split at its first
   `:`, with the value trimmed of surrounding spaces and tabs.
   - *Pattern:* the request path without its query or fragment, in ADR-0201 decision 3's rule: literal text in which `*`
     matches any run of characters, `/` included; `*` alone matches every path. A pattern is `*` or starts with `/` (a
     pattern like `a.txt` is refused, since no path matches it). Matching is case-sensitive, as paths are.
   - *Name:* an HTTP token of ASCII letters, digits and `-` (as route headers), not empty, not a reserved field (decision 5).
   - *Value:* one line, no CR, LF or NUL, at most 4096 characters in the whole item (`ConfigurationItemReader.MaxItemLength`).
     An empty value is allowed. The value is written as given; Structured Fields (RFC 9651), `RateLimit` and `Digest` values
     are the test's text and `surl` does not parse or check them, so a test can send a malformed one on purpose.
   - The item is read as one string; in a `-K` file the usual quoting applies (`add-header = "*=Cache-Status: surl; hit"`).
3. **Repeat and order.** Repeatable, at most 64 (past it exit 2, as `--set-cookie`). The matching items are written in the
   order given, after every field the answer already has. The same name given twice, or already present, is two lines, never
   merged and never replaced, because a test of a client's duplicate-field handling is the point. (This is how `--set-cookie`
   works too.) Nothing is replaced, so the precedence against a route's own `headers` is: the route's fields first, then the
   added ones.
4. **Which answers.** Every answer the HTTP request handler gives, because a field is not a body:
   - served files, directory listings, scripted routes, `404`, `403`, `401` and the other `4xx` and `5xx` the answerer and the
     login, upload-limit and fault rules choose, `304` and `HEAD`, whatever the status;
   - HTTP/1.1, HTTP/2 (`https`, `h2c`) and HTTP/3, one decorator for all, names lower-cased on HTTP/2 and HTTP/3 by those
     writers as for every field.

   Not given a field: a response written before a request is parsed or handled (a `400` for a malformed request line, a
   connection dropped or delayed by a fault rule, an interim `100 Continue`), the proxy and CONNECT tunnel answers of
   `Surl.Protocol.HttpProxy`, and the WebSocket and RTSP servers (the option names the HTTP server's answers).
   The `Surl.Protocol.HttpProxy` server and every other protocol ignore the option.
5. **Reserved fields, refused at parse.** A name, compared without case, that the server owns:
   `Content-Length`, `Transfer-Encoding`, `Connection`, `Keep-Alive`, `Proxy-Connection`, `Upgrade`, `TE`, `Trailer`,
   `Host`, `Content-Type`, `Content-Encoding`, `Content-Range`, `Set-Cookie` (use `--set-cookie`), `WWW-Authenticate` and
   `Proxy-Authenticate` (the login policy's). Each is exit 2 (`FailedInit`), `surl: option --add-header: <reason>`, the
   reason one of:
   - `needs <pattern>=<Name>: <value>` (no `=` or no `:`);
   - `the path pattern must be * or start with /`;
   - `the field name must be letters, digits and - only`;
   - `the field <Name> is set by the server` (the name, never the value), with `, use --set-cookie` for `Set-Cookie`;
   - `the field value must be one line of text` (CR, LF or NUL);
   - `the item is too long`;
   - `no more than 64 fields`.
   Neither the pattern nor the value is echoed, so a secret in either does not reach a log. Any other field, including
   `Location`, `Retry-After`, `Cache-Status`, `Priority`, `RateLimit`, `RateLimit-Policy`, `Content-Digest`, `Repr-Digest`,
   `Alt-Svc`, `Link` and `Strict-Transport-Security`, is allowed.
6. **Off unless asked, and nothing widened.** With no `--add-header` every answer is byte for byte as before. A field only
   describes an answer the server gives anyway; the reserved fields that could change framing, authentication or who may do
   what are refused. No warning is therefore needed (as for `--set-cookie`, ADR-0189 decision 1).
7. **The hosts.**
   - `surl`: `--add-header '<pattern>=<Name>: <value>'`, repeatable, and `add-header = "..."` in a `-K` file. A bad item
     is exit 2 as in decision 5.
   - `Surl.Api`: `SurlServerOptions.ResponseHeaders`, an `IList<string>`, empty by default, one option value per item,
     composed as `--add-header <item>` once per item in order, after `Cookies` and before `Seeds`, as `Cookies` is
     (ADR-0189 amendment 1). A null item is an `ArgumentException`; every other refusal is `surl`'s, thrown as
     `SurlServerStartException`.
   - `surl-mcp`: `start_server`'s `arguments` carry `--add-header` as they carry every `surl` word, through
     `StartServerSafetyCheck` unchanged. No dedicated field is added: the option takes no path and widens nothing. A later
     array field (`response_headers`, up to 64) would only grow the schema. A refused item is `isError` with `surl`'s
     text.
   - The control endpoint starts no server (ADR-0189 amendment 2), so it has no field.
   - `--aihelp`: the option sits in category `http` only (the `http` topic page and `--aihelp all`), argument `<field>`
     described as "Add a response field (repeatable)" (the longer wording overran the 79-column help page, BL-2618), default "no fields added".
     Its example and prose are BL-2620's.
8. **The RateLimit quota is served by routes, with no new mechanism** (ADR-0201 amendment, decision 8). `--add-header` adds
   the fixed `RateLimit-Policy` or `RateLimit` value to every answer; the count that turns the answer into `429` past N
   requests is two routes (`times=N` with status 200, then a `429` route with `Retry-After`), seeded by `--seed`,
   `SurlServerOptions.Seeds` or `start_server`'s `seeds`. A `RateLimit` whose `remaining` falls with each request is
   routes, one per step, each with `times=1`: `--add-header` is static by design. Making a field's value depend on
   the request count is not built; it is filed when asked for.
9. **How a test observes it.** The fields are fixed configuration, so nothing new is published. The exchange recording
   (`RecordExchanges`, `SurlServer.Exchanges`) already holds the answer bytes, header lines included, and a test asserts on
   those, as on `Set-Cookie`. No `SurlEvent` is added, so ADR-0171 has nothing to extend.
10. **Where it lives.** A type in `Surl.Protocol.Http.UnitLibrary` (`ResponseHeaderDefinition`: pattern and field, with the
    match) and a decorator, `ResponseHeaderHandler`, beside `CookieHandler` and composed with it for HTTP/1.x, HTTP/2 and
    HTTP/3 (BL-2617). The reader (`ConfiguredResponseHeaderReader`, as `ConfiguredCookieReader`) is in
    `Surl.Cli.UnitLibrary`, which owns the refusal texts of decision 5; the list reaches the servers through
    `ComposedProtocolServices` (BL-2618). The HTTP protocol server still references no other protocol server.

## Consequences

- Seven recipes the book waits on are served with no further host code: Structured Fields (console, C#, agent), RateLimit
  (console, agent) and Content-Digest (console, agent). BL-2619 gives the C# and agent twins, BL-2620 the `--aihelp` help.
- A `Content-Digest` on a served file is possible: `--add-header "/a.txt=Content-Digest: sha-256=:<base64>:"`. `surl`
  does not compute the digest; a test writes the value it wants the client to see, right or wrong.
- Not built here, to be filed when asked for: a per-listener key (`on-listener`, as cookies), a field removed or replaced
  by the option, a value computed from the answer (a real `Content-Digest`), a per-request count, and a list that changes
  while a server runs.
- The reserved list is closed. A field added to it later only refuses what was accepted before, which is a decision of its
  own.
