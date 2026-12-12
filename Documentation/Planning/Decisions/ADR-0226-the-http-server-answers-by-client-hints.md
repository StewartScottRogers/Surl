# ADR-0226 — The HTTP server answers by client hints: `--accept-ch`, `--critical-ch`, `--vary`, and a `ClientHintRuleAppliedEvent`

- **Status:** Accepted
- **Date:** 2026-12-12
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12, in BL-2772, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22,
  recipe `client-hints-send-user-agent-client-hints` and its agent twin: today the hints arrive and the same file is served
  whatever they say).
- **Builds on:** [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md) (the oracle),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles),
  [ADR-0171](ADR-0171-how-a-new-surlevent-kind-reaches-surl-api-surl-mcp-and-the-control-endpoint.md) (a new event kind and its hosts),
  [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) (routes: precedence, path patterns),
  [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) (`--add-header`: path patterns, reserved fields, the
  three hosts), [ADR-0214](ADR-0214-the-http-server-serves-compression-dictionaries.md) (a decorator that merges into `Vary`).
- **Amends:** nothing. ADR-0209's reserved list stays closed: `Accept-CH`, `Critical-CH` and `Vary` stay allowed in
  `--add-header` (decision 9).
- **Acted on by:** BL-2773 (the server), BL-2774 (the options), BL-2775 (`Surl.Api` and `surl-mcp`), BL-2776 (`--aihelp`),
  BL-2777 (the upstream curl pin) and BL-2878 (the event), which this ADR files or amends (decision 12).
- **Oracle:** the specifications, with upstream curl for its own side. RFC 8942 (HTTP Client Hints) judges `Accept-CH` and
  the `Vary` rule; RFC 9110 section 12.5.5 judges `Vary`. **`Critical-CH` is not in RFC 8942**: the RFC defines only
  `Accept-CH` (section 3.1). `Critical-CH` is defined by the Internet-Draft `draft-davidben-http-client-hint-reliability-02`
  (Benjamin, 30 November 2020, expired, "Experimental"), section 3, which is what browsers implement; the task's wording
  "RFC 8942 ... `Critical-CH`" is corrected here. Pinned upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`,
  SHA-256 0E773709...8778, `--help all` read 2026-12-11) has no client-hint option, sends no `Sec-CH-*` field unless given
  with `-H`, never reads `Accept-CH`, never retries on `Critical-CH`, and prints a `Vary` field only with `-i` or `-D`.
  No byte of upstream curl is pinned by this ADR, so none was measured here; BL-2777 records the `-H` requests and the
  answers with `Record-CurlExchange.ps1`. The Curl port is not evidence.
- **Verified.** Both texts were downloaded to disk and read in full on 2026-12-12: `rfc-editor.org/rfc/rfc8942.txt` (514
  lines; sections 2.1, 2.2, 3.1, 3.2, 4.2) and `ietf.org/archive/id/draft-davidben-http-client-hint-reliability-02.txt`
  (672 lines; section 3, read to its step 3). The draft's later steps (the retry, its loop guard in step 2) were read in
  outline only; nothing here depends on them, because `surl` is a server and the retry is the client's.

## Context

Read from source on 2026-12-12:

- `HttpRequestAnswerer` decides every answer for HTTP/1.x, HTTP/2 and HTTP/3 (ADR-0081 decision 8): after the login, the
  faults and the upload limit, a matching route answers (ADR-0201 decision 4), else the content store answers `GET` and
  `HEAD` from the file at the request path. Nothing in it reads a request field other than for conditions, ranges, login
  and `Accept-Encoding`/`Available-Dictionary` (ADR-0214), so a `Sec-CH-UA-Mobile: ?1` request gets the same file as one
  without it. The conditions (`If-None-Match`, `If-Modified-Since`), `Range` and `ETag` all work on whichever file the
  answerer chose, so choosing the file early is enough for them to hold.
- Response decorators exist (`CookieHandler`, the `--add-header` handler, `CompressionDictionaryHandler`, which merges into an
  existing `Vary` and leaves `Vary: *` as it is) and are composed for HTTP/1.x, HTTP/2 and HTTP/3 alike.
- `--add-header '*=Accept-CH: Sec-CH-UA-Mobile'` (ADR-0209) already sends the advertisement, as plain text: it checks no
  token, joins nothing, and cannot say that a hint is critical.
- The routes store (ADR-0201) matches on method and path only; matching on a header is listed there as "not built, to be
  filed when asked for". A route's body is text or base64 bytes, never a content-store file.
- RFC 8942 section 3.1: `Accept-CH` is a Structured Field `sf-list` of Tokens (MUST); a user agent MUST ignore the opt-in
  over a non-secure scheme; the opt-in is bound to the origin and replaces the previous one. Section 2.2: a server that
  adapts the response to a hint MUST generate `Vary` naming the hint when the resource is cacheable; it MUST ignore hints it
  does not understand. Section 4.2: a hint negotiated with `Accept-CH` MUST have a field name that is an `sf-token`; the
  `Sec-` prefix keeps scripts from setting it, and `CH-` is the convention. Draft section 3: `Critical-CH` is an `sf-list`
  of Tokens, each of which SHOULD also be in `Accept-CH` and `Vary`; the user agent retries a safe-method request once when
  a critical hint was not sent and would be now.

## Decision

1. **Three options, one for each thing a test sets, off unless asked.**
   - `--accept-ch <pattern>=<hint>[,<hint>...]` adds `Accept-CH` (RFC 8942 section 3.1).
   - `--critical-ch <pattern>=<hint>[,<hint>...]` adds `Critical-CH`.
   - `--vary <pattern>=<Field>:<value>=<file>` serves `<file>` instead of the path's own file when the request's `<Field>`
     matches `<value>`, and adds `Vary`.
   Each is repeatable, at most 64 items per option (past it exit 2, as `--set-cookie` and `--add-header`), and `accept-ch =`,
   `critical-ch =` and `vary =` in a `-K` file. With none of them every answer is byte for byte as before (decision 11).
2. **Why `--accept-ch` is its own option and not `--add-header` plus `--vary`.** ADR-0209 writes a field's text as given and
   checks none of it. `Accept-CH` has a grammar (sf-list of Tokens, RFC 8942 section 3.1 and 4.2) and a test of a client
   wants one correct line from several rules, so the option checks each hint, joins the hints of every matching item into one
   line and writes it once. `--accept-ch` and `--critical-ch` check what `--add-header` cannot, and `--critical-ch` can
   refuse a hint `Accept-CH` does not name (decision 4). `--add-header` still works for an invalid or duplicated `Accept-CH`,
   which a test of a client's tolerance may want; the two never interact (no merge, no replacement), so `--add-header` plus
   `--accept-ch` is two `Accept-CH` lines on purpose.
3. **Grammar of `--accept-ch` and `--critical-ch`.** Split at the first `=`. Left: a path pattern, ADR-0209 decision 2's rule
   (`*` or starting with `/`; `*` matches any run of characters, `/` included; case-sensitive; the path without query or
   fragment). Right: one to 32 hints separated by `,`, each trimmed of spaces and tabs.
   - *Hint:* an HTTP token of ASCII letters, digits and `-` only (a subset of `sf-token`, RFC 8942 section 4.2, as route and
     `--add-header` names are), not empty, and written as the test gave it. Duplicates (without case) are written once, the
     first spelling kept. `surl` does not check that a hint is one a browser sends: any name is allowed, so a test can
     advertise `Sec-CH-Made-Up` (RFC 8942 section 2.2: a receiver ignores what it does not know). The set of real hints
     (`Sec-CH-UA`, `Sec-CH-UA-Mobile`, `Sec-CH-UA-Platform`, `Sec-CH-Prefers-Color-Scheme`, `Save-Data`, `Device-Memory` ...) is
     not listed or checked, so the option never needs an edit when a new hint is defined (open for extension).
   - The item is at most `ConfigurationItemReader.MaxItemLength` (4096) characters.
4. **`Critical-CH` needs `Accept-CH`.** Each hint of a `--critical-ch` item must appear in a `--accept-ch` item with the
   identical pattern text, or the item is refused at parse (the draft says each critical token SHOULD be in `Accept-CH` and
   `Vary`; a stand-in that cannot send the unadvertised, contradictory pair by accident is more useful, and a test that wants
   the contradiction writes `--add-header` as in decision 2). The rule needs the `--accept-ch` item to be given too, in any
   order; it is checked once all options are read. `Critical-CH` is written on the same answers and in the same shape as
   `Accept-CH`. `surl` does nothing else for it: the retry is the user agent's, and the server's side is that an answer to
   the first request (no critical hint) and to the retry (hint present) both carry the fields and are chosen by the rules, so
   a browser-like test sees two requests in the recording and two different bodies. The server does not withhold the body or
   answer a different status for a missing critical hint (nothing in the draft asks it to).
5. **Which answers carry `Accept-CH` and `Critical-CH`.** Every answer the HTTP request handler gives for a path the item's
   pattern matches (decision 4 of ADR-0209: files, listings, routes, `404`, `403`, `401`, other errors, `304`, `HEAD`, on
   HTTP/1.x, HTTP/2 and HTTP/3), one decorator for all. Not given: the answers ADR-0209 lists as not given a field (a `400` for
   a malformed request, an interim `100`, a dropped or delayed connection), the proxy and tunnel answers, WebSocket and RTSP.
   The advertisement is sent over `http` and `https` alike. RFC 8942 section 3.1 says a user agent ignores it over a
   non-secure scheme, but ignoring is the client's job and a stand-in over `http` is how most tests run; withholding it
   would make a test unable to see it. This is stated in `--aihelp`, not warned about (it widens nothing).
6. **Grammar of `--vary`.** `<pattern>=<Field>:<value>=<file>`.
   - *Pattern:* as decision 3.
   - *Field:* an HTTP token of letters, digits and `-` only, up to the first `:` after the first `=`. Compared without case.
     Any field is allowed (`Accept-Language`, `Sec-CH-UA-Mobile`, `X-Tenant`), not only a client hint: RFC 8942 section 2.2
     describes `Vary` over a hint, but selecting by any request field is the same mechanism and `Vary` is the same line. The
     reserved fields of ADR-0209 decision 5 are not refused here, since the option only reads them; `Authorization` and
     `Cookie` are refused, because `Vary` would then name a secret field and the value is echoed in an event (decision 8).
   - *Value:* everything between that `:` and the **last** `=` of the item, trimmed of spaces and tabs, at most 256 bytes. It
     is matched against the request's value of the field as a whole, case-sensitively, by ADR-0201 decision 3's rule (`*`
     matches any run of characters). `?1` is therefore literal, and `Sec-CH-UA=*"Firefox"*` is possible. A value containing `=`
     is fine (UA brand lists contain it), which is why the file is split at the last `=`; consequently a file name never
     contains `=` (refused). An empty value matches an empty field.
   - *File:* a path in the content store, which is the served folder, `--content` and `put_file`, as the request path is. A
     leading `/` is optional (`mobile.html` is `/mobile.html`). It is not a local path (it never leaves the content store, so
     `PathConfinement` has nothing to check). Refused: empty, CR, LF, NUL, a backslash, a `.` or `..` segment.
   - Refusals are exit 2 (`FailedInit`), `surl: option --vary: <reason>`, with the reason one of: `needs <pattern>=<Field>:<value>=<file>`;
     `the path pattern must be * or start with /`; `the field name must be letters, digits and - only`;
     `the field <Name> cannot select a file` (the name, never the value); `the value is too long`;
     `the file name must be a path in the served folder`; `the item is too long`; `no more than 64 rules`. For
     `--accept-ch` and `--critical-ch`: `needs <pattern>=<hint>[,<hint>...]`; `the path pattern must be * or start with /`;
     `the hint name must be letters, digits and - only`; `no more than 32 hints`; `the hint <Name> is not in an --accept-ch
     item with the same pattern` (`--critical-ch` only); `the item is too long`; `no more than 64 items`. Neither a pattern
     nor a value is echoed.
7. **How rules combine, and the answer when none matches.** For a `GET` or `HEAD` request, the rules whose pattern matches the
   request path are tried **in the order given**; the **first** whose field matches (the field present, its value, several
   field lines joined with `, `, matching the rule's value) chooses its file. No rule matching, or no field present, serves
   the **path's own file**, exactly as without the option: the fallback is the file already there, and no `--vary` item is
   needed to name it (a test that wants `/` to fall back to a different file adds a last rule whose value is `*`; an absent
   field still matches no rule, so the fallback is then the path's own file). Two rules for the same field and different values
   are therefore a switch, and a more specific rule goes first. A rule whose file is not in the content store when it is
   chosen answers `404` (the rule chose; hiding the miss by falling back would make a test pass against a typo), and
   `surl` says so on the event (decision 8). A rule applies to a request the routes store does not answer (a route replaces the
   file, ADR-0201 decision 4, and the rule never sees the request), and after the login, faults and upload limit.
   `PUT`, `POST`, `DELETE` and the other methods are untouched. Conditions, `Range`, the `ETag` and `Last-Modified` are those
   of the chosen file, so a conditional request for `/` with `Sec-CH-UA-Mobile: ?1` is answered from `mobile.html`'s validators,
   and its `ETag` differs from the fallback's whenever the two files differ.
8. **`Vary` names every field a rule reads.** On every `200`, `206` and `304` answer to a `GET` or `HEAD` for a path at least
   one `--vary` pattern matches, `Vary` names the field of **every** rule whose pattern matches that path (not only the rule
   that matched, not only when one matched), once each, in the order the rules were given, and, for a path a `--critical-ch`
   pattern matches, each critical hint (the draft's SHOULD). The answers that come from a route, the other statuses, and the
   other methods carry no `Vary` from this option. `Vary` already present (a route's field, `--add-header`, ADR-0214) is merged
   into: the missing tokens are appended after the ones it has, and `Vary: *` is left as it is (as ADR-0214 decision 5 does)
   RFC 8942 section 2.2 and 3.2 and RFC 9110 section 12.5.5 are why: a cache must key on every field the choice
   can depend on, including when no rule matched this time (RFC 9110: `Vary` is how a cache learns the selected response is
   not valid for another value of the field).
9. **Reserved fields and the existing options.** `Vary`, `Accept-CH` and `Critical-CH` stay allowed in `--add-header` (ADR-0209
   decision 5's list is closed and is not touched). Nothing in this ADR changes ADR-0209's behaviour.
10. **Observable: one event, rules are configuration and not a store.**
    - A `ClientHintRuleAppliedEvent` (`Surl.Protocol.Abstractions`, a sibling of `CookieReceivedEvent`, ADR-0189 decision 5) is
      published once per `GET` or `HEAD` request whose path any `--vary` pattern matches, before the reply: `ExchangeId`,
      `Scheme`, `Path` (the request path), `RuleNumber` (the 1-based position of the rule among the `--vary` items as given,
      `0` when none matched), `Field`, `Value` (the request's value of that rule's field, cut to 256 bytes as
      `CookieReceivedEvent`'s are; empty when `RuleNumber` is `0` or the request had no such field) and `File` (the content-store
      path the rule chose; empty when `RuleNumber` is `0`). A test therefore learns **which rule** chose the file, or that none
      did, from `SurlServer.Events` (`Surl.Api`), `surl-mcp`'s event tools and the control endpoint's event feed, with no wiring
      of its own. The exchange recording already holds the answer's `Vary`, `Accept-CH` and body bytes as for any field, so no
      event is published for the advertisement itself.
    - **The rules are configuration, not a store.** They are as `--add-header` and `--set-cookie` are: fixed at start, one
      model for every host, never reset by `ResetAsync`. A store (ADR-0200) is for data a test seeds, resets and snapshots
      between tests inside one instance; a test that wants other rules starts another instance on port 0, which the stand-in
      principles already make cheap, and a test that wants a different answer per call can already script routes. A
      `client-hints` store with `add_rule`, so a test can change the rules mid-run, is filed when asked for, and it can be added
      without repurposing anything here (the option's items would become its seed). A route that matches on a request field
      (ADR-0201's "matching on header", not built) could one day script the same answer; `--vary` is not that: it names a file
      already in the content store, so a test that serves site fixtures with `--directory` writes no body in a flag.
11. **Secure by default, deterministic, composable.** Nothing here widens what a peer may do: an advertisement is a response
    field, a rule only chooses among files the content store already serves to that peer, and the login, the faults and the
    upload limit run before it. No warning is therefore printed (as for `--set-cookie` and `--add-header`). Nothing reads
    the clock or a random number, so an answer is the same every run. Several protocols compose as before: the options name
    only the HTTP server, and a `put_file`, an FTP or an SFTP upload of `mobile.html` is what the rule then serves, since the
    content store is shared (ADR-0171). With none of the three options, and for every request no pattern matches, every answer,
    the recording and the events are as before.
12. **The hosts, and where each piece lives.**
    - `surl`: the three options and their `-K` keys. The category is `http` only; the `--aihelp http` topic describes each
      option, their grammar, the fallback, the merge into `Vary` and that the advertisement is sent over `http`. Argument
      names in the help list are `<pattern>=<hints>` for `--accept-ch` and `--critical-ch` and `<pattern>=<field>:<value>=<file>`
      for `--vary`; defaults "no hints advertised" and "no file chosen by a field".
    - `Surl.Api`: three `IList<string>` members of `SurlServerOptions`, empty by default, one option value per item:
      `AcceptClientHints`, `CriticalClientHints` and `ClientHintVariants`. `SurlServerArguments.Compose` writes `--accept-ch`,
      then `--critical-ch`, then `--vary`, once per item in order, after `ResponseHeaders` and before `Seeds` (ADR-0209
      decision 7's position). A null item is an `ArgumentException`; every other refusal is `surl`'s, thrown as
      `SurlServerStartException`.
    - `surl-mcp`: `start_server`'s `arguments` carry the three options like every `surl` word, through `StartServerSafetyCheck`
      unchanged (a file name is a content-store path, not a local path, so `PathConfinement` has nothing to confine). No
      dedicated field is added: a later array field would only grow the schema. A refused item is `isError` with `surl`'s text.
      The event reaches the agent through `get_exchanges` and the event tools like every event.
    - The control endpoint starts no server, so it has no field.
    - Types: `ClientHintHeaderRules` (the advertisements, thread-safe, with no store concept) and `ClientHintVariantRules`
      (the rules, with the match) in `Surl.Protocol.Http.UnitLibrary`; a decorator `ClientHintHandler` beside `CookieHandler`
      adds `Accept-CH`, `Critical-CH` and `Vary` for HTTP/1.x, HTTP/2 and HTTP/3; `HttpRequestAnswerer` asks the rules for
      the file to serve and publishes the event. The readers (`ConfiguredClientHintReader`, as `ConfiguredResponseHeaderReader`)
      are in `Surl.Cli.UnitLibrary`, which owns the refusal texts of decision 6; the lists reach the servers through
      `ComposedProtocolServices`. The HTTP protocol server still references no other protocol server.

## Consequences

- **Tasks (all Backlog, none started).** Filed or amended 2026-12-12:
  - BL-2878 (new): the `ClientHintRuleAppliedEvent` record in `Surl.Protocol.Abstractions`, so BL-2773 can publish it.
  - BL-2773 (amended): the decorator and the rules in the HTTP server, depending on BL-2878 as well as BL-2617.
  - BL-2774 (amended): `--accept-ch`, `--critical-ch` and `--vary`, with ADR-0226's grammar and refusals.
  - BL-2775 (amended): `AcceptClientHints`, `CriticalClientHints` and `ClientHintVariants`.
  - BL-2776 (amended): the `--aihelp http` prose and the example.
  - BL-2777 (amended): the upstream curl pin, on the three options.
- A browser-like test covers the whole round trip with no browser: `curl -i http://127.0.0.1:8080/` (or the test's own client)
  sees `Accept-CH` and `Vary`, a second request carrying `Sec-CH-UA-Mobile: ?1` gets `mobile.html`, and `Events` shows rule 1
  chosen. A test of a cache puts a proxy in front and asserts on `Vary` alone.
- Not built here, to be filed when asked for: a `client-hints` store (decision 10), a `Critical-CH` answer that differs while
  a critical hint is missing, a rule that matches on more than one field, a rule on a listener, `Permissions-Policy` and
  `Accept-CH-Lifetime` (obsolete), `Sec-CH-UA` brand-list parsing in a rule (a `*` glob serves it), a rule whose file is
  a route, and a different status for a miss.
- Two statements here depend on texts read on 2026-12-12: RFC 8942 (final, and unlikely to change) and the
  expired `Critical-CH` draft (which may be replaced). If the draft moves into a Fetch or HTML specification section, decision
  4's `SHOULD` is re-read there; the option does not change.

## Alternatives considered

- **`--accept-ch` as `--add-header`.** Rejected (decision 2): a field line with no check of the token grammar and no merge,
  and no way to relate `Critical-CH` to `Accept-CH`. It stays available for the cases it serves.
- **A route that matches on a field.** The natural home when it exists (ADR-0201 lists it as not built), but it scripts text
  or base64 bodies, not a served file, and it would not add `Vary` for fields it reads. Decision 10 leaves it open as an
  addition that does not repurpose `--vary`.
- **A `client-hints` store.** Rejected for now (decision 10): it adds a store, three operations, snapshot and restore for a
  setting a test fixes once.
- **A rule falling back to a named file (`--vary-default`).** Rejected: the path's own file is the fallback, already there,
  and a `*` rule names any other (decision 7).
- **Sending the advertisement only over `https`.** Rejected (decision 5): the client ignores it over `http`, but a test
  that asserts the server sent it would then need TLS for nothing.
- **A list of known hints.** Rejected (decision 3): a closed list is an edit for every hint the web defines.

## Log

- 2026-12-12: Decided in BL-2772. RFC 8942 and the Critical-CH draft downloaded and read; `Critical-CH` is the draft's, not
  RFC 8942's. No upstream curl byte measured or pinned; BL-2777 measures.
