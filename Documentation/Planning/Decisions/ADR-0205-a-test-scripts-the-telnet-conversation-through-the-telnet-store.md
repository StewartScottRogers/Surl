# ADR-0205 — A test scripts the TELNET conversation through the `telnet` store

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2542, from the
  stand-in fitness audit's gap G6 (the TELNET server has no store and no seed). Builds on the stand-in principles of
  2026-11-05 and secure by default.
- **Builds on:** [ADR-0025](ADR-0025-how-the-telnet-server-answers.md) (how the server answers),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 3 to 5,
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (stores and their generic
  operations), [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) and
  [ADR-0204](ADR-0204-a-test-seeds-xmpp-rosters-and-offline-messages-through-the-xmpp-store.md) (the pattern followed).
- **Judged by:** RFC 854 and upstream curl 8.21.0 (ADR-0003): a pinned build, run against the scripted server, prints the
  scripted banner, prompt and reply unchanged.

## Context

Read from source on 2026-12-10: `TelnetProtocolServer` sent a fixed banner, echoed each line and ended on `quit`. It was
registered as `_ => new TelnetProtocolServer()`, so a test of a device-CLI or banner-driven client could neither give it a
banner or a prompt nor choose a reply to a line, and could not read back what its client typed.

Measured with the pinned upstream curl 8.21.0 (`Record-CurlExchange.ps1 -Raw`, fixture
`Protocols/Terminal/Surl.Protocol.Telnet.UnitTests/Fixtures/scripted-conversation`): after the negotiation, curl prints the
bytes of the server's banner, of its prompt and of its replies to the lines it sends, with the TELNET commands taken out,
exit 0 - `Welcome to router\r\nrouter> version 1.2\r\nrouter> bye\r\n` for the input `show version` and `quit`. Nothing about
a scripted text changes how curl negotiates.

## Decision

1. **A new store, `telnet`; not a content file.** `TelnetScript` (in `Surl.Protocol.Telnet.UnitLibrary`, thread-safe, one per
   server instance, no static state) holds the banner, the prompt, the rules and the lines received.
   `TelnetScriptStoreRegistration` in `Surl.Composition` joins it to the registry as the `telnet` store (a `StoreName`, not a
   `StoreKind` member), held by an instance that serves `telnet`. Being a store it is seedable at start, resettable,
   snapshottable and restorable, observable, and reached by `--seed`, `Surl.Api`, the control endpoint and `surl-mcp` with no
   new option and no new host code. A content-store file was rejected: a script is a handful of values a test sets and reads
   back, and the content store is per-path bytes.
2. **Operations.** `set_banner` (`text`), `set_prompt` (`text`) and `add_reply` (`line`, `reply`, optional `match`) are seeds;
   `list_script` lists the rules and `read_lines` reads back the lines clients sent. Text is UTF-8, at most 65536 bytes; a
   banner or reply sends each of its lines ended CRLF whatever line endings it was given, and empty text sends nothing (an
   empty banner removes the banner). A `line` that is empty or holds a line ending, a `match` other than `exact` or
   `prefix`, text over the limit and more than 1000 rules are the store's own refusal with the cause. The configuration only
   grows.
3. **Semantics.** The banner replaces the default one, after the opening negotiation. The prompt is written, with no line
   ending, after the banner and after each answered line, echoed or scripted. A completed line is compared as UTF-8 bytes,
   case-sensitively, with each rule in the order added (`exact`: equal; `prefix`: starts with); the first match's reply is sent
   in place of the echo. A line no rule matches is echoed as before, and `quit`, in any case, always ends the session with
   `bye` and is never answered by a rule. Fault rules still come first (ADR-0138, ADR-0141). With nothing scripted the bytes
   sent are exactly those of before.
4. **Observation.** Seeds publish `StoreChangedEvent` (`telnet`, `Seeded`, `banner`, `prompt` or the rule's `r<n>`);
   a rule answering a line is one exchange-log note; `read_lines` gives each line a client sent (not `quit`, at most 1000)
   with the rule that answered it; reset and restore publish `Reset` and `Restored`.
5. **Reset, snapshot, restore.** Reset forgets the banner, prompt, rules, recorded lines and the rule counter (there is no
   `keep_on_reset`: a test seeds again); snapshot copies all of it, its size the text bytes; restore puts it back.
6. **Deterministic.** No clock and no randomness is involved; rule identifiers count from `r1`.
7. **Off unless asked.** An empty script changes nothing.

## Consequences

- Not built in this decision, to be filed when asked for: regular-expression or case-insensitive rules, replies chosen by
  the number of times a line was sent, option negotiation scripted by a test, a reply sent after a delay (a `delay` fault rule
  covers holding any answer), and scripting the `echo-and-close` mode of ADR-0080.
- Cross-protocol: a test seeds the script over `--seed`, `Surl.Api` or the control endpoint, runs its device-CLI client and
  asserts on `read_lines`; the same instance can serve HTTP with `routes` for a client that uses both.
